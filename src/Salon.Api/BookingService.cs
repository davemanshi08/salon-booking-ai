using System.Data;
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Salon.Core;

namespace Salon.Api;

public sealed record BookRequest(string ServiceCode, int StaffId, DateTime StartUtc, string GuestName, string GuestPhone);

public abstract record BookOutcome
{
    public sealed record Created(Appointment Appointment, bool Replayed) : BookOutcome;
    public sealed record Invalid(string Reason) : BookOutcome;
    public sealed record SlotTaken : BookOutcome;
}

public sealed class BookingService(SalonDbContext db, TimeProvider clock, SalonMetrics metrics, ILogger<BookingService> log)
{
    public async Task<IReadOnlyList<Slot>> AvailabilityAsync(string serviceCode, DateOnly day, int? staffId, CancellationToken ct)
    {
        var service = await db.Services.FindAsync([serviceCode.ToUpperInvariant()], ct);
        if (service is null) return [];
        var (from, to) = DayRange(day);
        var staff = await db.Staff.AsNoTracking().ToListAsync(ct);
        var existing = await db.Appointments.AsNoTracking()
            .Where(a => a.StartUtc < to && a.EndUtc > from && a.Status == AppointmentStatus.Booked)
            .ToListAsync(ct);
        return AvailabilityEngine.FindSlots(day, service, staff, existing, clock.GetUtcNow().UtcDateTime, staffId);
    }

    public async Task<BookOutcome> BookAsync(BookRequest r, string? idempotencyKey, CancellationToken ct)
    {
        if (idempotencyKey is not null)
        {
            var prior = await db.Appointments.AsNoTracking().FirstOrDefaultAsync(a => a.IdempotencyKey == idempotencyKey, ct);
            if (prior is not null) return new BookOutcome.Created(prior, Replayed: true);
        }

        if (string.IsNullOrWhiteSpace(r.GuestName) || r.GuestName.Length > 80)
            return new BookOutcome.Invalid("Guest name is required (max 80 characters).");
        if (!PhoneNumber.IsValid(r.GuestPhone))
            return new BookOutcome.Invalid("Phone number must be 10–15 digits, optionally starting with +.");

        var start = DateTime.SpecifyKind(r.StartUtc, DateTimeKind.Utc);
        // Re-run availability inside a serializable transaction so two concurrent requests can't take the same slot.
        // (Skipped on non-relational providers such as the in-memory test database.)
        await using var tx = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
            : null;
        var slots = await AvailabilityAsync(r.ServiceCode, DateOnly.FromDateTime(start), r.StaffId, ct);
        var slot = slots.FirstOrDefault(s => s.StartUtc == start);
        if (slot is null)
        {
            metrics.SlotConflicts.Add(1);
            return new BookOutcome.SlotTaken();
        }

        var appt = new Appointment
        {
            StaffId = r.StaffId,
            ServiceCode = r.ServiceCode.ToUpperInvariant(),
            GuestName = r.GuestName.Trim(),
            GuestPhone = PhoneNumber.Normalise(r.GuestPhone),
            StartUtc = slot.StartUtc,
            EndUtc = slot.EndUtc,
            IdempotencyKey = idempotencyKey,
        };
        db.Appointments.Add(appt);
        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);

        metrics.Bookings.Add(1, new KeyValuePair<string, object?>("service", appt.ServiceCode));
        log.LogInformation("Booked {Service} with staff {StaffId} at {Start} for guest {Phone}",
            appt.ServiceCode, appt.StaffId, appt.StartUtc, PhoneNumber.Mask(appt.GuestPhone));
        return new BookOutcome.Created(appt, Replayed: false);
    }

    public async Task<bool> CancelAsync(int id, CancellationToken ct)
    {
        var appt = await db.Appointments.FindAsync([id], ct);
        if (appt is null || appt.Status != AppointmentStatus.Booked) return false;
        appt.Status = AppointmentStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        metrics.Cancellations.Add(1);
        return true;
    }

    private static (DateTime from, DateTime to) DayRange(DateOnly day)
    {
        var from = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        return (from, from.AddDays(1));
    }
}

public static class PhoneNumber
{
    public static string Normalise(string raw) =>
        (raw.TrimStart().StartsWith('+') ? "+" : "") + new string(raw.Where(char.IsDigit).ToArray());

    public static bool IsValid(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (raw.Any(c => !(char.IsDigit(c) || c is '+' or ' ' or '-'))) return false;
        var digits = raw.Count(char.IsDigit);
        return digits is >= 10 and <= 15;
    }

    /// <summary>Keeps PII out of logs: +919876543210 → +91******3210.</summary>
    public static string Mask(string phone) =>
        phone.Length <= 7 ? "****" : phone[..3] + new string('*', phone.Length - 7) + phone[^4..];
}

/// <summary>Custom metrics exported through any OpenTelemetry / Azure Monitor listener.</summary>
public sealed class SalonMetrics
{
    public const string MeterName = "Salon.Booking";
    public Counter<long> Bookings { get; }
    public Counter<long> Cancellations { get; }
    public Counter<long> SlotConflicts { get; }

    public SalonMetrics(IMeterFactory factory)
    {
        var meter = factory.Create(MeterName);
        Bookings = meter.CreateCounter<long>("salon.bookings.created");
        Cancellations = meter.CreateCounter<long>("salon.bookings.cancelled");
        SlotConflicts = meter.CreateCounter<long>("salon.bookings.slot_conflicts");
    }
}
