namespace Salon.Core;

public sealed class Staff
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public TimeOnly ShiftStart { get; set; } = new(9, 0);
    public TimeOnly ShiftEnd { get; set; } = new(18, 0);
    /// <summary>Comma-separated service codes this person is trained for.</summary>
    public string Skills { get; set; } = "";
    public bool CanPerform(string serviceCode) =>
        Skills.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
              .Contains(serviceCode, StringComparer.OrdinalIgnoreCase);
}

public sealed class SalonService
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public int DurationMinutes { get; set; }
    public decimal Price { get; set; }
}

public enum AppointmentStatus { Booked, Cancelled, Completed }

public sealed class Appointment
{
    public int Id { get; set; }
    public int StaffId { get; set; }
    public required string ServiceCode { get; set; }
    public required string GuestName { get; set; }
    public required string GuestPhone { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Booked;
    /// <summary>Client-supplied key so retried requests (or an AI agent retrying a tool call) don't double-book.</summary>
    public string? IdempotencyKey { get; set; }
}

public sealed record Slot(int StaffId, string StaffName, DateTime StartUtc, DateTime EndUtc);
