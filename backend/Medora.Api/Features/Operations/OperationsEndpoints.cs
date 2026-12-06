using System.Globalization;
using System.Security.Claims;
using System.Text;
using Medora.Api.Data;
using Medora.Api.Domain;
using Medora.Api.Features.Appointments;
using Medora.Api.Features.Scheduling;
using Medora.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Medora.Api.Features.Operations;

public record NotificationDto(long Id, string Type, string Title, string Message, int? AppointmentId, bool IsRead, DateTimeOffset CreatedAt);
public record MessageDto(long Id, string Channel, string Recipient, string? Subject, string Body, string Status, string Provider, DateTimeOffset CreatedAt);

public static class OperationsEndpoints
{
    public static void MapOperationsEndpoints(this RouteGroupBuilder api)
    {
        var n = api.MapGroup("/notifications").WithTags("Notifications");
        n.MapGet("", async (ClaimsPrincipal user, MedoraDbContext db, bool? unreadOnly) =>
        {
            var uid = user.UserId();
            var q = db.Notifications.AsNoTracking().Where(x => x.UserId == uid);
            if (unreadOnly == true) q = q.Where(x => !x.IsRead);
            var list = await q.OrderByDescending(x => x.CreatedAtUtc).Take(100).ToListAsync();
            return Results.Ok(list.Select(x => new NotificationDto(x.Id, x.Type, x.Title, x.Message, x.AppointmentId, x.IsRead,
                ClinicTime.ToClinic(new DateTimeOffset(x.CreatedAtUtc, TimeSpan.Zero)))));
        });
        n.MapGet("/unread-count", async (ClaimsPrincipal user, MedoraDbContext db) =>
            Results.Ok(new { count = await db.Notifications.CountAsync(x => x.UserId == user.UserId() && !x.IsRead) }));
        n.MapPost("/{id:long}/read", async (long id, ClaimsPrincipal user, MedoraDbContext db) =>
        {
            var rows = await db.Notifications.Where(x => x.Id == id && x.UserId == user.UserId()).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsRead, true));
            return rows == 0 ? ApiResults.NotFound() : Results.NoContent();
        });
        n.MapPost("/read-all", async (ClaimsPrincipal user, MedoraDbContext db) =>
        {
            var uid = user.UserId();
            await db.Notifications.Where(x => x.UserId == uid && !x.IsRead).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsRead, true));
            return Results.NoContent();
        });

        // Simulated email/SMS log. Bodies never contain verification/reset/invitation tokens (see SimulatedEmailSender).
        api.MapGet("/messages", async (MedoraDbContext db, string? channel) =>
        {
            var q = db.OutboundMessages.AsNoTracking();
            if (Enum.TryParse<MessageChannel>(channel, true, out var ch)) q = q.Where(m => m.Channel == ch);
            var list = await q.OrderByDescending(m => m.Id).Take(200).ToListAsync();
            return Results.Ok(list.Select(m => new MessageDto(m.Id, m.Channel.ToString(), m.Recipient, m.Subject, m.Body, m.Status.ToString(), m.Provider,
                ClinicTime.ToClinic(new DateTimeOffset(m.CreatedAtUtc, TimeSpan.Zero)))));
        }).RequireAuthorization(Policies.Admin).WithTags("Notifications");

        var d = api.MapGroup("/dashboard").WithTags("Dashboard");
        d.MapGet("/patient", PatientDashboard).RequireAuthorization(Policies.Patient);
        d.MapGet("/doctor", DoctorDashboard).RequireAuthorization(Policies.Doctor);
        d.MapGet("/admin", AdminDashboard).RequireAuthorization(Policies.Admin);

        var r = api.MapGroup("/reports").WithTags("Reports").RequireAuthorization(Policies.Staff);
        r.MapGet("/summary", Summary);
        r.MapGet("/appointments.csv", AppointmentsCsv);
    }

    private static readonly AppointmentStatus[] Active = [AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn];

    private static async Task<IResult> PatientDashboard(ClaimsPrincipal user, MedoraDbContext db, SlotService slots, IOptions<ClinicOptions> clinic)
    {
        var uid = user.UserId();
        var now = slots.Now;
        var mine = db.Appointments.Where(a => a.Patient.UserId == uid);
        var upcoming = await mine.CountAsync(a => a.EndAt >= now && Active.Contains(a.Status));
        var completed = await mine.CountAsync(a => a.Status == AppointmentStatus.Completed);
        var unread = await db.Notifications.CountAsync(x => x.UserId == uid && !x.IsRead);
        var next = await AppointmentEndpoints.WithDetails(db).AsNoTracking().Where(a => a.Patient.UserId == uid && a.EndAt >= now && Active.Contains(a.Status))
            .OrderBy(a => a.StartAt).FirstOrDefaultAsync();
        var firstName = await db.Users.Where(u => u.Id == uid).Select(u => u.FirstName).FirstAsync();
        return Results.Ok(new
        {
            firstName, upcoming, completed, unreadNotifications = unread, clinicTime = now,
            nextAppointment = next is null ? null : AppointmentEndpoints.ToDto(next, false, now, clinic.Value),
        });
    }

    private static async Task<IResult> DoctorDashboard(ClaimsPrincipal user, MedoraDbContext db, SlotService slots, IOptions<ClinicOptions> clinic)
    {
        var uid = user.UserId();
        var now = slots.Now;
        var dayStart = new DateTimeOffset(now.Date, ClinicTime.Offset);
        var today = await AppointmentEndpoints.WithDetails(db).AsNoTracking()
            .Where(a => a.Doctor.UserId == uid && a.StartAt >= dayStart && a.StartAt < dayStart.AddDays(1) && a.Status != AppointmentStatus.Cancelled)
            .OrderBy(a => a.StartAt).ToListAsync();
        var ids = today.Select(a => a.Id).ToList();
        var withRecords = await db.MedicalRecords.Where(m => ids.Contains(m.AppointmentId)).Select(m => m.AppointmentId).ToListAsync();
        var upcomingWeek = await db.Appointments.CountAsync(a => a.Doctor.UserId == uid && a.StartAt >= dayStart.AddDays(1) && a.StartAt < dayStart.AddDays(8) && a.Status == AppointmentStatus.Confirmed);
        var doctor = await db.Doctors.Include(x => x.User).Include(x => x.Specialization).AsNoTracking().FirstAsync(x => x.UserId == uid);
        return Results.Ok(new
        {
            doctorId = doctor.Id, firstName = doctor.User.FirstName, lastName = doctor.User.LastName, specialization = doctor.Specialization.Name,
            todayTotal = today.Count, waiting = today.Count(a => a.Status == AppointmentStatus.CheckedIn),
            completed = today.Count(a => a.Status == AppointmentStatus.Completed), upcomingWeek,
            onlineToday = today.Count(a => a.ConsultationType == ConsultationType.Online && a.Status != AppointmentStatus.Cancelled),
            onlineWithoutLink = today.Count(a => a.ConsultationType == ConsultationType.Online && a.Status == AppointmentStatus.Confirmed && a.MeetingLinkUpdatedAtUtc == null),
            unreadNotifications = await db.Notifications.CountAsync(x => x.UserId == uid && !x.IsRead),
            today = today.Select(a => AppointmentEndpoints.ToDto(a, withRecords.Contains(a.Id), now, clinic.Value)),
        });
    }

    private static async Task<IResult> AdminDashboard(MedoraDbContext db, SlotService slots, IOptions<ClinicOptions> clinic)
    {
        var now = slots.Now;
        var dayStart = new DateTimeOffset(now.Date, ClinicTime.Offset);
        var today = await AppointmentEndpoints.WithDetails(db).AsNoTracking()
            .Where(a => a.StartAt >= dayStart && a.StartAt < dayStart.AddDays(1)).OrderBy(a => a.StartAt).ToListAsync();
        var revenue = today.SelectMany(a => a.Payments).Where(p => p.Status == PaymentStatus.Succeeded).Sum(p => p.Amount);
        return Results.Ok(new
        {
            clinicTime = now,
            total = today.Count(a => a.Status != AppointmentStatus.Cancelled),
            // Online consultations never arrive at the desk, so they are counted separately (D17).
            awaitingArrival = today.Count(a => a.Status == AppointmentStatus.Confirmed && a.ConsultationType == ConsultationType.InPerson),
            onlineToday = today.Count(a => a.ConsultationType == ConsultationType.Online && a.Status != AppointmentStatus.Cancelled),
            onlineWithoutLink = today.Count(a => a.ConsultationType == ConsultationType.Online && a.Status == AppointmentStatus.Confirmed && a.MeetingLinkUpdatedAtUtc == null),
            checkedIn = today.Count(a => a.Status == AppointmentStatus.CheckedIn),
            completed = today.Count(a => a.Status == AppointmentStatus.Completed),
            cancelled = today.Count(a => a.Status == AppointmentStatus.Cancelled),
            unpaid = today.Count(a => a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.NoShow && !a.Payments.Any(p => p.Status == PaymentStatus.Succeeded)),
            revenueToday = revenue,
            activeDoctors = await db.Doctors.CountAsync(x => x.IsActive && x.User.IsActive),
            patients = await db.Patients.CountAsync(),
            today = today.Select(a => AppointmentEndpoints.ToDto(a, false, now, clinic.Value)),
        });
    }

    // ---------- reports (database-driven; doctors are limited to their own data) ----------

    private static (DateTimeOffset from, DateTimeOffset to) Range(DateOnly? from, DateOnly? to, SlotService slots)
    {
        var today = DateOnly.FromDateTime(slots.Now.DateTime);
        var f = from ?? today.AddDays(-30); var t = to ?? today.AddDays(30);
        return (new DateTimeOffset(f.ToDateTime(TimeOnly.MinValue), ClinicTime.Offset), new DateTimeOffset(t.AddDays(1).ToDateTime(TimeOnly.MinValue), ClinicTime.Offset));
    }

    private static async Task<IResult> Summary(ClaimsPrincipal user, MedoraDbContext db, SlotService slots, DateOnly? from, DateOnly? to)
    {
        var (f, t) = Range(from, to, slots);
        var q = db.Appointments.AsNoTracking().Where(a => a.StartAt >= f && a.StartAt < t).VisibleTo(user);
        var appts = await q.Select(a => new
        {
            a.Status, a.DoctorId, Doctor = "Dr. " + a.Doctor.User.FirstName + " " + a.Doctor.User.LastName, Specialization = a.Doctor.Specialization.Name,
            a.PatientId, Patient = a.Patient.User.FirstName + " " + a.Patient.User.LastName, a.StartAt, a.Channel, a.ConsultationType,
            Payments = a.Payments.Select(p => new { p.Status, p.Method, p.Amount }).ToList(),
        }).ToListAsync();

        var byStatus = Enum.GetValues<AppointmentStatus>().Select(s => new { status = s.ToString(), count = appts.Count(a => a.Status == s) });
        var byDoctor = appts.GroupBy(a => new { a.DoctorId, a.Doctor, a.Specialization }).Select(g => new
        {
            doctorId = g.Key.DoctorId, doctor = g.Key.Doctor, specialization = g.Key.Specialization, total = g.Count(),
            completed = g.Count(a => a.Status == AppointmentStatus.Completed), cancelled = g.Count(a => a.Status == AppointmentStatus.Cancelled),
            noShow = g.Count(a => a.Status == AppointmentStatus.NoShow),
            revenue = g.SelectMany(a => a.Payments).Where(p => p.Status == PaymentStatus.Succeeded).Sum(p => p.Amount),
        }).OrderByDescending(x => x.total);
        var patientActivity = appts.GroupBy(a => new { a.PatientId, a.Patient }).Select(g => new
        {
            patientId = g.Key.PatientId, patient = g.Key.Patient, visits = g.Count(a => a.Status == AppointmentStatus.Completed),
            booked = g.Count(), cancelled = g.Count(a => a.Status == AppointmentStatus.Cancelled), noShow = g.Count(a => a.Status == AppointmentStatus.NoShow),
            lastAppointment = g.Max(a => a.StartAt),
        }).OrderByDescending(x => x.booked).Take(50);
        var payments = appts.SelectMany(a => a.Payments).ToList();
        object? paymentSummary = user.IsInRole(Roles.Admin) ? new
        {
            currency = "LKR",
            collected = payments.Where(p => p.Status == PaymentStatus.Succeeded).Sum(p => p.Amount),
            refunded = payments.Where(p => p.Status == PaymentStatus.Refunded).Sum(p => p.Amount),
            byMethod = payments.Where(p => p.Status == PaymentStatus.Succeeded).GroupBy(p => p.Method)
                .Select(g => new { method = g.Key.ToString(), count = g.Count(), amount = g.Sum(p => p.Amount) }),
            failedAttempts = payments.Count(p => p.Status == PaymentStatus.Failed),
            unpaidAppointments = appts.Count(a => a.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.NoShow) && !a.Payments.Any(p => p.Status == PaymentStatus.Succeeded)),
        } : null; // payment figures are Admin-only

        var sessions = await db.DoctorSessions.AsNoTracking().Where(s => s.EffectiveTo == null || s.EffectiveTo >= DateOnly.FromDateTime(slots.Now.DateTime))
            .Select(s => new { s.DoctorId, Doctor = "Dr. " + s.Doctor.User.FirstName + " " + s.Doctor.User.LastName, s.DayOfWeek, s.StartTime, s.EndTime, s.SlotMinutes, DoctorUserId = s.Doctor.UserId })
            .ToListAsync();
        if (user.IsInRole(Roles.Doctor)) sessions = sessions.Where(s => s.DoctorUserId == user.UserId()).ToList();

        return Results.Ok(new
        {
            from = f, to = t.AddDays(-1), total = appts.Count, byStatus, byDoctor, patientActivity, payments = paymentSummary,
            byChannel = appts.GroupBy(a => a.Channel).Select(g => new { channel = g.Key.ToString(), count = g.Count() }),
            byConsultationType = Enum.GetValues<ConsultationType>().Select(c => new
            {
                type = c.ToString(), count = appts.Count(a => a.ConsultationType == c),
                completed = appts.Count(a => a.ConsultationType == c && a.Status == AppointmentStatus.Completed),
            }),
            schedules = sessions.OrderBy(s => s.Doctor).ThenBy(s => s.DayOfWeek).ThenBy(s => s.StartTime)
                .Select(s => new { s.DoctorId, s.Doctor, day = s.DayOfWeek.ToString(), start = s.StartTime.ToString("HH:mm"), end = s.EndTime.ToString("HH:mm"), s.SlotMinutes }),
        });
    }

    private static async Task<IResult> AppointmentsCsv(ClaimsPrincipal user, MedoraDbContext db, SlotService slots, DateOnly? from, DateOnly? to)
    {
        var (f, t) = Range(from, to, slots);
        var rows = await AppointmentEndpoints.WithDetails(db).AsNoTracking().Where(a => a.StartAt >= f && a.StartAt < t).VisibleTo(user)
            .OrderBy(a => a.StartAt).ToListAsync();
        // The consultation type is exported; meeting links never are (D17).
        var sb = new StringBuilder("Reference,Date,Time,Doctor,Specialization,Patient,Status,Channel,ConsultationType,Payment,AmountLKR\r\n");
        foreach (var a in rows)
        {
            var local = ClinicTime.ToClinic(a.StartAt);
            var paid = a.Payments.FirstOrDefault(p => p.Status == PaymentStatus.Succeeded);
            sb.AppendJoin(',', Csv(a.Reference), local.ToString("yyyy-MM-dd"), local.ToString("HH:mm"),
                Csv($"Dr. {a.Doctor.User.FirstName} {a.Doctor.User.LastName}"), Csv(a.Doctor.Specialization.Name),
                Csv($"{a.Patient.User.FirstName} {a.Patient.User.LastName}"), a.Status, a.Channel, a.ConsultationType,
                paid is null ? "Pending" : paid.Method.ToString(), paid?.Amount.ToString("0.00", CultureInfo.InvariantCulture) ?? "");
            sb.Append("\r\n");
        }
        return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv",
            $"medora-appointments-{DateOnly.FromDateTime(f.DateTime):yyyyMMdd}.csv");
    }

    /// <summary>Quotes a CSV cell and neutralises spreadsheet formula injection.</summary>
    private static string Csv(string s)
    {
        if (s.Length > 0 && "=+-@".Contains(s[0])) s = "'" + s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
