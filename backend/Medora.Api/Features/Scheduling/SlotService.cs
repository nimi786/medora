using Medora.Api.Data;
using Medora.Api.Domain;
using Medora.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Medora.Api.Features.Scheduling;

public record Slot(DateTimeOffset StartAt, DateTimeOffset EndAt, bool Available);

/// <summary>
/// Computes bookable slots from a doctor's weekly sessions, minus leave and existing appointments.
/// All clinic times are Asia/Colombo (+05:30).
/// </summary>
public class SlotService(MedoraDbContext db, TimeProvider clock)
{
    /// <summary>Appointment statuses that occupy a slot (cancelled appointments release it).</summary>
    public static readonly AppointmentStatus[] Occupying =
        [AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn, AppointmentStatus.Completed, AppointmentStatus.NoShow];

    public DateTimeOffset Now => ClinicTime.ToClinic(clock.GetUtcNow());

    public async Task<List<Slot>> GetSlotsAsync(int doctorId, DateOnly date, int? ignoreAppointmentId = null, CancellationToken ct = default)
    {
        var dayStart = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), ClinicTime.Offset);
        var dayEnd = dayStart.AddDays(1);

        var sessions = await db.DoctorSessions.AsNoTracking()
            .Where(s => s.DoctorId == doctorId && s.DayOfWeek == date.DayOfWeek && s.EffectiveFrom <= date
                        && (s.EffectiveTo == null || s.EffectiveTo >= date))
            .OrderBy(s => s.StartTime).ToListAsync(ct);
        if (sessions.Count == 0) return [];

        var leaves = await db.DoctorLeaves.AsNoTracking()
            .Where(l => l.DoctorId == doctorId && l.StartAt < dayEnd && l.EndAt > dayStart).ToListAsync(ct);
        var booked = await db.Appointments.AsNoTracking()
            .Where(a => a.DoctorId == doctorId && a.StartAt < dayEnd && a.EndAt > dayStart
                        && Occupying.Contains(a.Status) && a.Id != (ignoreAppointmentId ?? 0))
            .Select(a => new { a.StartAt, a.EndAt }).ToListAsync(ct);

        var now = Now;
        var slots = new List<Slot>();
        foreach (var s in sessions)
        {
            for (var t = s.StartTime; t.AddMinutes(s.SlotMinutes) <= s.EndTime && t >= s.StartTime; t = t.AddMinutes(s.SlotMinutes))
            {
                var start = new DateTimeOffset(date.ToDateTime(t), ClinicTime.Offset);
                var end = start.AddMinutes(s.SlotMinutes);
                var free = start > now
                           && !leaves.Any(l => l.StartAt < end && l.EndAt > start)
                           && !booked.Any(b => b.StartAt < end && b.EndAt > start);
                slots.Add(new Slot(start, end, free));
                if (t.AddMinutes(s.SlotMinutes) < t) break; // guard against wrap-around at midnight
            }
        }
        return slots;
    }

    /// <summary>Returns the matching free slot or an error message.</summary>
    public async Task<(Slot? slot, string? error)> ValidateSlotAsync(int doctorId, DateTimeOffset startAt, int? ignoreAppointmentId = null, CancellationToken ct = default)
    {
        var local = ClinicTime.ToClinic(startAt);
        if (local <= Now) return (null, "The selected time is in the past.");
        var slots = await GetSlotsAsync(doctorId, DateOnly.FromDateTime(local.DateTime), ignoreAppointmentId, ct);
        var slot = slots.FirstOrDefault(s => s.StartAt == local);
        if (slot is null) return (null, "The selected time is not within the doctor's available sessions.");
        if (!slot.Available) return (null, "This time slot is no longer available. Please choose another time.");
        return (slot, null);
    }

    public async Task<DateTimeOffset?> NextAvailableAsync(int doctorId, DateOnly from, int days = 14, CancellationToken ct = default)
    {
        for (var d = from; d < from.AddDays(days); d = d.AddDays(1))
        {
            var slot = (await GetSlotsAsync(doctorId, d, null, ct)).FirstOrDefault(s => s.Available);
            if (slot is not null) return slot.StartAt;
        }
        return null;
    }
}
