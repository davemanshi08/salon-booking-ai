namespace Salon.Core;

/// <summary>
/// Pure function from (staff, existing appointments, service, day) to bookable slots.
/// No I/O, so it is easy to test exhaustively and reuse from the API and the MCP server.
/// </summary>
public static class AvailabilityEngine
{
    public const int SlotStepMinutes = 15;
    public const int CleanupBufferMinutes = 10;

    public static IReadOnlyList<Slot> FindSlots(
        DateOnly day,
        SalonService service,
        IEnumerable<Staff> staff,
        IEnumerable<Appointment> existing,
        DateTime nowUtc,
        int? staffId = null)
    {
        var duration = TimeSpan.FromMinutes(service.DurationMinutes);
        var buffer = TimeSpan.FromMinutes(CleanupBufferMinutes);
        var busy = existing.Where(a => a.Status == AppointmentStatus.Booked)
                           .GroupBy(a => a.StaffId)
                           .ToDictionary(g => g.Key, g => g.ToList());
        var slots = new List<Slot>();

        foreach (var person in staff.Where(s => s.CanPerform(service.Code) && (staffId is null || s.Id == staffId)))
        {
            var shiftStart = day.ToDateTime(person.ShiftStart, DateTimeKind.Utc);
            var shiftEnd = day.ToDateTime(person.ShiftEnd, DateTimeKind.Utc);
            var mine = busy.GetValueOrDefault(person.Id) ?? [];

            for (var start = shiftStart; start + duration <= shiftEnd; start = start.AddMinutes(SlotStepMinutes))
            {
                if (start <= nowUtc) continue;
                var end = start + duration;
                // A slot clashes if it overlaps an appointment, including the clean-up buffer after it.
                var clash = mine.Any(a => start < a.EndUtc + buffer && a.StartUtc < end + buffer);
                if (!clash) slots.Add(new Slot(person.Id, person.Name, start, end));
            }
        }
        return slots.OrderBy(s => s.StartUtc).ThenBy(s => s.StaffName).ToList();
    }
}
