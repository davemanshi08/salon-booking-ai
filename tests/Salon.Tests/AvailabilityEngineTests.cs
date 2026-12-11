using Salon.Core;
using Xunit;

namespace Salon.Tests;

public class AvailabilityEngineTests
{
    private static readonly DateOnly Day = new(2026, 12, 15);
    private static readonly DateTime Earlier = new(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);
    private static DateTime At(int h, int m = 0) => Day.ToDateTime(new TimeOnly(h, m), DateTimeKind.Utc);

    private static readonly SalonService Haircut = new() { Code = "HAIRCUT", Name = "Haircut", DurationMinutes = 45 };
    private static readonly Staff Riya = new() { Id = 1, Name = "Riya", Skills = "HAIRCUT", ShiftStart = new(9, 0), ShiftEnd = new(11, 0) };
    private static readonly Staff Meera = new() { Id = 3, Name = "Meera", Skills = "FACIAL" };

    [Fact]
    public void Generates_15_minute_slots_that_fit_inside_the_shift()
    {
        var slots = AvailabilityEngine.FindSlots(Day, Haircut, [Riya], [], Earlier);
        Assert.Equal(At(9), slots.First().StartUtc);
        Assert.Equal(At(10, 15), slots.Last().StartUtc); // 10:15 + 45 = 11:00, the shift end
        Assert.Equal(6, slots.Count);
    }

    [Fact]
    public void Skips_staff_without_the_skill()
        => Assert.Empty(AvailabilityEngine.FindSlots(Day, Haircut, [Meera], [], Earlier));

    [Fact]
    public void Respects_existing_appointments_plus_cleanup_buffer()
    {
        var booked = new Appointment { StaffId = 1, ServiceCode = "HAIRCUT", GuestName = "x", GuestPhone = "x", StartUtc = At(9, 30), EndUtc = At(10, 15) };
        var starts = AvailabilityEngine.FindSlots(Day, Haircut, [Riya], [booked], Earlier).Select(s => s.StartUtc).ToList();

        Assert.DoesNotContain(At(9), starts);      // 9:00–9:45 overlaps
        Assert.DoesNotContain(At(10, 15), starts); // starts inside 10-min buffer after 10:15
        Assert.Empty(starts);                      // nothing else fits in a 9–11 shift
    }

    [Fact]
    public void Ignores_cancelled_appointments()
    {
        var cancelled = new Appointment { StaffId = 1, ServiceCode = "HAIRCUT", GuestName = "x", GuestPhone = "x", StartUtc = At(9), EndUtc = At(9, 45), Status = AppointmentStatus.Cancelled };
        Assert.Equal(6, AvailabilityEngine.FindSlots(Day, Haircut, [Riya], [cancelled], Earlier).Count);
    }

    [Fact]
    public void Never_offers_slots_in_the_past()
    {
        var slots = AvailabilityEngine.FindSlots(Day, Haircut, [Riya], [], nowUtc: At(9, 40));
        Assert.All(slots, s => Assert.True(s.StartUtc > At(9, 40)));
    }
}
