using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using Medora.Api.Data;
using Medora.Api.Domain;
using Medora.Api.Features.Scheduling;
using Medora.Api.Infrastructure;
using Medora.Api.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Medora.Api.Features.Appointments;

public class BookRequest
{
    [Range(1, int.MaxValue)] public int DoctorId { get; set; }
    public DateTimeOffset StartAt { get; set; }
    [MaxLength(500)] public string? Reason { get; set; }
    /// <summary>Admin only: the patient being booked for. Ignored for patients.</summary>
    public int? PatientId { get; set; }
    /// <summary>"InPerson" (default when omitted) or "Online" (external Zoom meeting link, decision D17).</summary>
    [RegularExpression("^(InPerson|Online)$", ErrorMessage = "Consultation type must be InPerson or Online.")]
    public string? ConsultationType { get; set; }
}
public class CancelRequest { [MaxLength(500)] public string? Reason { get; set; } }
public class RescheduleRequest { public DateTimeOffset StartAt { get; set; } }
public class SimulatedPaymentRequest { [Required, RegularExpression("^(success|fail)$")] public string Outcome { get; set; } = "success"; }
public class MedicalRecordRequest
{
    [MaxLength(2000)] public string? Complaint { get; set; }
    [MaxLength(2000)] public string? Diagnosis { get; set; }
    [MaxLength(2000)] public string? Treatment { get; set; }
    [MaxLength(2000)] public string? Prescription { get; set; }
    [MaxLength(4000)] public string? Notes { get; set; }
    public DateOnly? FollowUpDate { get; set; }
}

public record PersonRef(int Id, string Name, string? Email, string? Phone);
public record DoctorRef(int Id, string Name, string Specialization, string Title, decimal Fee);
public record AppointmentDto(
    int Id, string Reference, string Status, DateTimeOffset StartAt, DateTimeOffset EndAt, string? Reason, string Channel,
    DoctorRef Doctor, PersonRef Patient, string PaymentStatus, decimal? AmountPaid, string? PaymentMethod,
    DateTimeOffset? CheckedInAt, string? CancelReason, bool HasMedicalRecord, bool CanPatientChange,
    // Online consultation (D17). The meeting link itself is NEVER part of this DTO; only whether one exists.
    string ConsultationType, bool HasMeetingLink, DateTimeOffset? JoinOpensAt, DateTimeOffset? JoinClosesAt);
public record MedicalRecordDto(int Id, int AppointmentId, string? Complaint, string? Diagnosis, string? Treatment,
    string? Prescription, string? Notes, DateOnly? FollowUpDate, DateTime UpdatedAtUtc, string DoctorName, DateTimeOffset AppointmentAt);

public static class AppointmentEndpoints
{
    public static void MapAppointmentEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/appointments").WithTags("Appointments");
        g.MapGet("", List);
        g.MapGet("/{id:int}", Get);
        g.MapPost("", Book).RequireAuthorization(p => p.RequireRole(Roles.Patient, Roles.Admin));
        g.MapPost("/{id:int}/cancel", Cancel).RequireAuthorization(p => p.RequireRole(Roles.Patient, Roles.Admin));
        g.MapPost("/{id:int}/reschedule", Reschedule).RequireAuthorization(p => p.RequireRole(Roles.Patient, Roles.Admin));
        g.MapPost("/{id:int}/check-in", CheckIn).RequireAuthorization(Policies.Admin);
        g.MapPost("/{id:int}/no-show", NoShow).RequireAuthorization(Policies.Staff);
        g.MapPost("/{id:int}/complete", Complete).RequireAuthorization(Policies.Doctor);
        g.MapPost("/{id:int}/reminders", SendReminder).RequireAuthorization(Policies.Admin);
        g.MapPost("/{id:int}/payments/simulated", PaySimulated).RequireAuthorization(Policies.Patient);
        g.MapPost("/{id:int}/payments/cash", PayCash).RequireAuthorization(Policies.Admin);
        g.MapGet("/{id:int}/medical-record", GetRecord).RequireAuthorization(p => p.RequireRole(Roles.Patient, Roles.Doctor));
        g.MapPut("/{id:int}/medical-record", SaveRecord).RequireAuthorization(Policies.Doctor);

        api.MapGet("/patients/{patientId:int}/history", PatientHistory).RequireAuthorization(Policies.Doctor).WithTags("Medical records");
    }

    // ---------- queries ----------

    internal static IQueryable<Appointment> WithDetails(MedoraDbContext db) => db.Appointments
        .Include(a => a.Doctor).ThenInclude(d => d.User)
        .Include(a => a.Doctor).ThenInclude(d => d.Specialization)
        .Include(a => a.Patient).ThenInclude(p => p.User)
        .Include(a => a.Payments);

    /// <summary>Restricts a query to what the caller may see (resource ownership, enforced server-side).</summary>
    internal static IQueryable<Appointment> VisibleTo(this IQueryable<Appointment> q, ClaimsPrincipal user)
    {
        var uid = user.UserId();
        return user.Role() switch
        {
            Roles.Admin => q,
            Roles.Doctor => q.Where(a => a.Doctor.UserId == uid),
            _ => q.Where(a => a.Patient.UserId == uid),
        };
    }

    private static async Task<IResult> List(ClaimsPrincipal user, MedoraDbContext db, SlotService slots, IOptions<ClinicOptions> clinic,
        string? scope, DateOnly? date, DateOnly? from, DateOnly? to, int? doctorId, int? patientId, string? status, string? q, int? take)
    {
        var query = WithDetails(db).AsNoTracking().VisibleTo(user);
        var now = slots.Now;
        if (scope == "upcoming") query = query.Where(a => a.EndAt >= now && (a.Status == AppointmentStatus.Confirmed || a.Status == AppointmentStatus.CheckedIn));
        else if (scope == "past") query = query.Where(a => a.EndAt < now || a.Status == AppointmentStatus.Completed || a.Status == AppointmentStatus.Cancelled || a.Status == AppointmentStatus.NoShow);
        if (date is { } d) { var s = DayStart(d); query = query.Where(a => a.StartAt >= s && a.StartAt < s.AddDays(1)); }
        if (from is { } f) { var s = DayStart(f); query = query.Where(a => a.StartAt >= s); }
        if (to is { } t) { var s = DayStart(t).AddDays(1); query = query.Where(a => a.StartAt < s); }
        if (doctorId is { } did) query = query.Where(a => a.DoctorId == did);
        if (patientId is { } pid) query = query.Where(a => a.PatientId == pid);
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<AppointmentStatus>(status, true, out var st)) query = query.Where(a => a.Status == st);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(a => a.Reference.Contains(term) || (a.Patient.User.FirstName + " " + a.Patient.User.LastName).Contains(term)
                                     || (a.Doctor.User.FirstName + " " + a.Doctor.User.LastName).Contains(term));
        }
        query = scope == "past" ? query.OrderByDescending(a => a.StartAt) : query.OrderBy(a => a.StartAt);
        var list = await query.Take(Math.Clamp(take ?? 200, 1, 500)).ToListAsync();
        var ids = list.Select(a => a.Id).ToList();
        var withRecords = await db.MedicalRecords.Where(m => ids.Contains(m.AppointmentId)).Select(m => m.AppointmentId).ToListAsync();
        return Results.Ok(list.Select(a => ToDto(a, withRecords.Contains(a.Id), now, clinic.Value)));
    }

    private static async Task<IResult> Get(int id, ClaimsPrincipal user, MedoraDbContext db, SlotService slots, IOptions<ClinicOptions> clinic)
    {
        var a = await WithDetails(db).AsNoTracking().VisibleTo(user).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        return Results.Ok(ToDto(a, await db.MedicalRecords.AnyAsync(m => m.AppointmentId == id), slots.Now, clinic.Value));
    }

    // ---------- booking ----------

    private static async Task<IResult> Book(BookRequest req, ClaimsPrincipal user, MedoraDbContext db, SlotService slots,
        NotificationService notify, IEmailSender email, IOptions<ClinicOptions> clinic)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var isAdmin = user.Role() == Roles.Admin;
        Patient? patient = isAdmin
            ? await db.Patients.Include(p => p.User).FirstOrDefaultAsync(p => p.Id == req.PatientId)
            : await db.Patients.Include(p => p.User).FirstOrDefaultAsync(p => p.UserId == user.UserId());
        if (patient is null) return isAdmin ? ApiResults.Validation("patientId", "Select a patient.") : ApiResults.Forbidden();
        if (!patient.User.IsActive) return ApiResults.BadRequest("This patient account is deactivated.");

        var doctor = await db.Doctors.Include(d => d.User).Include(d => d.Specialization).FirstOrDefaultAsync(d => d.Id == req.DoctorId);
        if (doctor is null || !doctor.IsActive || !doctor.User.IsActive) return ApiResults.Validation("doctorId", "This doctor is not available for booking.");
        var type = req.ConsultationType == nameof(ConsultationType.Online) ? ConsultationType.Online : ConsultationType.InPerson;
        if (type == ConsultationType.Online && !clinic.Value.OnlineConsultationEnabled)
            // The code lets the frontend explain this case instead of treating it like a taken slot (Phase 5).
            return Results.Problem(statusCode: 409, title: "Online consultations are not available at the moment. Please book an in-person visit.",
                extensions: new Dictionary<string, object?> { ["code"] = "online_unavailable" });

        // Serializable transaction + unique time-block indexes = no double booking, even under concurrency.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var (slot, error) = await slots.ValidateSlotAsync(doctor.Id, req.StartAt);
        if (slot is null) return ApiResults.Conflict(error!);

        var appt = new Appointment
        {
            Reference = NewReference(), PatientId = patient.Id, DoctorId = doctor.Id, StartAt = slot.StartAt, EndAt = slot.EndAt,
            Reason = req.Reason?.Trim(), Channel = isAdmin ? BookingChannel.Reception : BookingChannel.Online,
            ConsultationType = type, BookedByUserId = user.UserId(), Status = AppointmentStatus.Confirmed,
        };
        appt.OccupyTimeBlocks(); // online consultations occupy the doctor's time exactly like in-person visits
        appt.StatusHistory.Add(new AppointmentStatusChange { ToStatus = AppointmentStatus.Confirmed, ChangedByUserId = user.UserId(), Note = type == ConsultationType.Online ? "Booked (online consultation)" : "Booked" });
        db.Appointments.Add(appt);
        var when = ClinicTime.Format(appt.StartAt);
        var kind = type == ConsultationType.Online ? "online consultation" : "appointment";
        notify.Add(patient.UserId, "AppointmentConfirmed", "Appointment confirmed",
            $"Your {kind} {appt.Reference} with Dr. {doctor.User.FirstName} {doctor.User.LastName} is confirmed for {when}.");
        notify.Add(doctor.UserId, "AppointmentBooked", type == ConsultationType.Online ? "New online consultation" : "New appointment",
            $"{patient.User.FirstName} {patient.User.LastName} booked {when} ({appt.Reference})."
            + (type == ConsultationType.Online ? " Please add the Zoom meeting link." : ""));
        try
        {
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateException ex) when (IsSlotConflict(ex))
        {
            return ApiResults.Conflict(ex.InnerException!.Message.Contains("UX_TimeBlocks_Patient")
                ? "The patient already has another appointment at this time."
                : "This time slot was just booked by someone else. Please choose another time.");
        }

        await email.SendAsync(new EmailMessage(patient.User.Email!, $"Appointment confirmed – {appt.Reference}",
            $"Dear {patient.User.FirstName}, your {kind} with Dr. {doctor.User.FirstName} {doctor.User.LastName} is confirmed for {when}. Consultation fee: LKR {doctor.ConsultationFee:N2}."
            + (type == ConsultationType.Online
                ? $" This is an online consultation through an external Zoom meeting. Sign in to Medora and open the appointment to join, from {clinic.Value.OnlineJoinOpensMinutesBefore} minutes before the start time."
                : ""),
            AppointmentId: appt.Id));
        var created = await WithDetails(db).AsNoTracking().FirstAsync(a => a.Id == appt.Id);
        return Results.Created($"/api/appointments/{appt.Id}", ToDto(created, false, slots.Now, clinic.Value));
    }

    private static async Task<IResult> Reschedule(int id, RescheduleRequest req, ClaimsPrincipal user, MedoraDbContext db, SlotService slots,
        NotificationService notify, IEmailSender email, IOptions<ClinicOptions> clinic)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var a = await WithDetails(db).Include(x => x.TimeBlocks).VisibleTo(user).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        if (a.Status != AppointmentStatus.Confirmed) return ApiResults.Conflict("Only confirmed appointments can be rescheduled.");
        if (user.Role() == Roles.Patient && !PatientMayChange(a, slots.Now, clinic.Value))
            return ApiResults.Conflict($"Appointments can only be changed online up to {clinic.Value.PatientChangeCutoffHours} hours before the start time. Please contact the clinic.");

        var (slot, error) = await slots.ValidateSlotAsync(a.DoctorId, req.StartAt, ignoreAppointmentId: a.Id);
        if (slot is null) return ApiResults.Conflict(error!);
        var old = a.StartAt;
        db.AppointmentTimeBlocks.RemoveRange(a.TimeBlocks);
        await db.SaveChangesAsync(); // release old blocks inside the same transaction
        a.StartAt = slot.StartAt; a.EndAt = slot.EndAt; a.UpdatedAtUtc = DateTime.UtcNow;
        a.OccupyTimeBlocks();
        a.StatusHistory.Add(new AppointmentStatusChange { FromStatus = a.Status, ToStatus = a.Status, ChangedByUserId = user.UserId(), Note = $"Rescheduled from {ClinicTime.Format(old)}" });
        var msg = $"Appointment {a.Reference} has been moved from {ClinicTime.Format(old)} to {ClinicTime.Format(a.StartAt)}.";
        notify.Add(a.Patient.UserId, "AppointmentRescheduled", "Appointment rescheduled", msg, a.Id);
        // Phase 6: an online consultation keeps its meeting link, so the doctor is reminded to move the Zoom meeting too
        // (whoever rescheduled it). The link itself is never part of a notification.
        notify.Add(a.Doctor.UserId, "AppointmentRescheduled", "Appointment rescheduled", msg + (a.ConsultationType == ConsultationType.Online
            ? " This is an online consultation: please change the meeting time in Zoom, or replace the meeting link if the invitation changed." : ""), a.Id);
        try { await db.SaveChangesAsync(); await tx.CommitAsync(); }
        catch (DbUpdateException ex) when (IsSlotConflict(ex)) { return ApiResults.Conflict("That time slot is no longer available."); }
        await email.SendAsync(new EmailMessage(a.Patient.User.Email!, $"Appointment rescheduled – {a.Reference}", msg, AppointmentId: a.Id));
        return Results.Ok(ToDto(a, await db.MedicalRecords.AnyAsync(m => m.AppointmentId == id), slots.Now, clinic.Value));
    }

    private static async Task<IResult> Cancel(int id, CancelRequest req, ClaimsPrincipal user, MedoraDbContext db, SlotService slots,
        NotificationService notify, IEmailSender email, IOptions<ClinicOptions> clinic)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var a = await WithDetails(db).Include(x => x.TimeBlocks).VisibleTo(user).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        if (a.Status != AppointmentStatus.Confirmed) return ApiResults.Conflict("Only confirmed appointments can be cancelled.");
        var byClinic = user.Role() == Roles.Admin;
        if (!byClinic && !PatientMayChange(a, slots.Now, clinic.Value))
            return ApiResults.Conflict($"Appointments can only be cancelled online up to {clinic.Value.PatientChangeCutoffHours} hours before the start time. Please contact the clinic.");

        Transition(a, AppointmentStatus.Cancelled, user.UserId(), byClinic ? "Cancelled by clinic" : "Cancelled by patient");
        a.CancelReason = string.IsNullOrWhiteSpace(req.Reason) ? (byClinic ? "Cancelled by clinic" : "Cancelled by patient") : req.Reason.Trim();
        db.AppointmentTimeBlocks.RemoveRange(a.TimeBlocks); // frees the slot
        await OnlineConsultationEndpoints.RemoveLinkAsync(db, a); // a cancelled consultation keeps no meeting link
        // Simulated refund rule (D4): any successful payment is refunded when the appointment is cancelled
        // (patients can only cancel before the cut-off; clinic cancellations are always refunded).
        var refunded = false;
        foreach (var p in a.Payments.Where(p => p.Status == PaymentStatus.Succeeded)) { p.Status = PaymentStatus.Refunded; refunded = true; }
        var msg = $"Appointment {a.Reference} on {ClinicTime.Format(a.StartAt)} was cancelled." + (refunded ? " Your payment has been refunded (simulated)." : "");
        notify.Add(a.Patient.UserId, "AppointmentCancelled", "Appointment cancelled", msg, a.Id);
        notify.Add(a.Doctor.UserId, "AppointmentCancelled", "Appointment cancelled", msg, a.Id);
        await db.SaveChangesAsync();
        await email.SendAsync(new EmailMessage(a.Patient.User.Email!, $"Appointment cancelled – {a.Reference}", msg, AppointmentId: a.Id));
        return Results.Ok(ToDto(a, false, slots.Now, clinic.Value));
    }

    // ---------- clinic workflow ----------

    private static async Task<IResult> CheckIn(int id, ClaimsPrincipal user, MedoraDbContext db, SlotService slots, NotificationService notify, IOptions<ClinicOptions> clinic)
    {
        var a = await WithDetails(db).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        if (a.Status != AppointmentStatus.Confirmed) return ApiResults.Conflict("Only confirmed appointments can be checked in.");
        if (a.ConsultationType == ConsultationType.Online) return ApiResults.Conflict("Online consultations do not need check-in.");
        if (DateOnly.FromDateTime(ClinicTime.ToClinic(a.StartAt).DateTime) != DateOnly.FromDateTime(slots.Now.DateTime))
            return ApiResults.Conflict("Patients can only be checked in on the day of their appointment.");
        Transition(a, AppointmentStatus.CheckedIn, user.UserId(), "Patient checked in at reception");
        a.CheckedInAt = slots.Now;
        notify.Add(a.Doctor.UserId, "PatientCheckedIn", "Patient checked in",
            $"{a.Patient.User.FirstName} {a.Patient.User.LastName} has arrived for {ClinicTime.ToClinic(a.StartAt):hh:mm tt} ({a.Reference}).", a.Id);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(a, false, slots.Now, clinic.Value));
    }

    private static async Task<IResult> NoShow(int id, ClaimsPrincipal user, MedoraDbContext db, SlotService slots, IOptions<ClinicOptions> clinic)
    {
        var a = await WithDetails(db).VisibleTo(user).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        if (a.Status != AppointmentStatus.Confirmed) return ApiResults.Conflict("Only confirmed appointments can be marked as no-show.");
        if (a.StartAt > slots.Now) return ApiResults.Conflict("An appointment cannot be marked as no-show before it starts.");
        Transition(a, AppointmentStatus.NoShow, user.UserId(), "Marked as no-show");
        await OnlineConsultationEndpoints.RemoveLinkAsync(db, a);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(a, false, slots.Now, clinic.Value));
    }

    private static async Task<IResult> Complete(int id, ClaimsPrincipal user, MedoraDbContext db, SlotService slots, NotificationService notify, IOptions<ClinicOptions> clinic)
    {
        var a = await WithDetails(db).VisibleTo(user).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        if (a.Status is not (AppointmentStatus.CheckedIn or AppointmentStatus.Confirmed))
            return ApiResults.Conflict("Only confirmed or checked-in appointments can be completed.");
        var hasRecord = await db.MedicalRecords.AnyAsync(m => m.AppointmentId == id);
        if (!hasRecord) return ApiResults.Conflict("Please save the consultation notes before completing the appointment.");
        Transition(a, AppointmentStatus.Completed, user.UserId(), "Consultation completed");
        await OnlineConsultationEndpoints.RemoveLinkAsync(db, a); // the meeting is over: the link is no longer kept
        notify.Add(a.Patient.UserId, "AppointmentCompleted", "Consultation completed",
            $"Your consultation with Dr. {a.Doctor.User.FirstName} {a.Doctor.User.LastName} ({a.Reference}) is complete.", a.Id);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(a, true, slots.Now, clinic.Value));
    }

    private static async Task<IResult> SendReminder(int id, MedoraDbContext db, IEmailSender email, ISmsSender sms, NotificationService notify, IOptions<ClinicOptions> clinic)
    {
        var a = await WithDetails(db).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        if (a.Status != AppointmentStatus.Confirmed) return ApiResults.Conflict("Reminders can only be sent for confirmed appointments.");
        var text = Reminders.Text(a, clinic.Value);
        notify.Add(a.Patient.UserId, "AppointmentReminder", "Appointment reminder", text, a.Id);
        await db.SaveChangesAsync();
        await email.SendAsync(new EmailMessage(a.Patient.User.Email!, $"Reminder – {a.Reference}", text, AppointmentId: a.Id));
        if (!string.IsNullOrWhiteSpace(a.Patient.User.PhoneNumber)) await sms.SendAsync(a.Patient.User.PhoneNumber!, text, a.Id);
        return Results.Ok(new { message = "Reminder sent (simulated email/SMS and in-app notification)." });
    }

    // ---------- payments (SIMULATED — no real card data is ever collected) ----------

    private static async Task<IResult> PaySimulated(int id, SimulatedPaymentRequest req, ClaimsPrincipal user, MedoraDbContext db,
        NotificationService notify, SlotService slots, IOptions<ClinicOptions> clinic)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var a = await WithDetails(db).VisibleTo(user).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        return await RecordPayment(a, PaymentMethod.SimulatedCard, req.Outcome == "success", null, db, notify, slots, clinic.Value);
    }

    private static async Task<IResult> PayCash(int id, ClaimsPrincipal user, MedoraDbContext db, NotificationService notify,
        SlotService slots, IOptions<ClinicOptions> clinic)
    {
        var a = await WithDetails(db).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        return await RecordPayment(a, PaymentMethod.Cash, true, user.UserId(), db, notify, slots, clinic.Value);
    }

    private static async Task<IResult> RecordPayment(Appointment a, PaymentMethod method, bool success, Guid? recordedBy,
        MedoraDbContext db, NotificationService notify, SlotService slots, ClinicOptions clinic)
    {
        if (a.Status is AppointmentStatus.Cancelled or AppointmentStatus.NoShow) return ApiResults.Conflict("This appointment can no longer be paid.");
        if (a.Payments.Any(p => p.Status == PaymentStatus.Succeeded)) return ApiResults.Conflict("This appointment has already been paid.");
        var payment = new Payment
        {
            AppointmentId = a.Id, Amount = a.Doctor.ConsultationFee, Currency = "LKR", Method = method,
            Status = success ? PaymentStatus.Succeeded : PaymentStatus.Failed,
            TransactionReference = (method == PaymentMethod.Cash ? "CASH-" : "SIM-") + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)),
            PaidAtUtc = success ? DateTime.UtcNow : null, RecordedByUserId = recordedBy,
        };
        a.Payments.Add(payment);
        notify.Add(a.Patient.UserId, success ? "PaymentReceived" : "PaymentFailed", success ? "Payment received" : "Payment failed",
            success ? $"LKR {payment.Amount:N2} received for {a.Reference} ({(method == PaymentMethod.Cash ? "cash at reception" : "simulated card payment")}). Ref {payment.TransactionReference}."
                    : $"The simulated card payment for {a.Reference} failed. No money was taken. You can try again or pay at reception.", a.Id);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("UX_Payments_OneSucceeded") == true)
        { return ApiResults.Conflict("This appointment has already been paid."); }
        return success
            ? Results.Ok(ToDto(a, false, slots.Now, clinic))
            : Results.Problem(statusCode: 402, title: "The simulated payment was declined. No money was taken.",
                extensions: new Dictionary<string, object?> { ["transactionReference"] = payment.TransactionReference });
    }

    // ---------- medical records (doctor write; patient read own; Admin never) ----------

    private static async Task<IResult> GetRecord(int id, ClaimsPrincipal user, MedoraDbContext db, AuditService audit)
    {
        var a = await WithDetails(db).AsNoTracking().VisibleTo(user).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        var r = await db.MedicalRecords.AsNoTracking().FirstOrDefaultAsync(m => m.AppointmentId == id);
        if (r is null) return ApiResults.NotFound("No consultation notes have been recorded for this appointment.");
        audit.Add(user.UserId(), "MedicalRecord.Read", nameof(MedicalRecord), r.Id.ToString());
        await db.SaveChangesAsync();
        var dto = ToRecordDto(r, a);
        // The doctor's private notes are never sent to the patient (only the clinical summary is).
        return Results.Ok(user.IsInRole(Roles.Patient) ? dto with { Notes = null } : dto);
    }

    private static async Task<IResult> SaveRecord(int id, MedicalRecordRequest req, ClaimsPrincipal user, MedoraDbContext db, AuditService audit)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var a = await WithDetails(db).VisibleTo(user).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        if (a.Status is AppointmentStatus.Cancelled or AppointmentStatus.NoShow) return ApiResults.Conflict("Notes cannot be recorded for this appointment.");
        if (a.StartAt > ClinicTime.ToClinic(DateTimeOffset.UtcNow).AddHours(12)) return ApiResults.Conflict("Consultation notes can only be recorded on or after the appointment day.");
        var r = await db.MedicalRecords.FirstOrDefaultAsync(m => m.AppointmentId == id);
        if (r is null) { r = new MedicalRecord { AppointmentId = id, PatientId = a.PatientId, DoctorId = a.DoctorId }; db.MedicalRecords.Add(r); }
        r.Complaint = req.Complaint?.Trim(); r.Diagnosis = req.Diagnosis?.Trim(); r.Treatment = req.Treatment?.Trim();
        r.Prescription = req.Prescription?.Trim(); r.Notes = req.Notes?.Trim(); r.FollowUpDate = req.FollowUpDate; r.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
        audit.Add(user.UserId(), "MedicalRecord.Write", nameof(MedicalRecord), r.Id.ToString());
        await db.SaveChangesAsync();
        return Results.Ok(ToRecordDto(r, a));
    }

    private static async Task<IResult> PatientHistory(int patientId, ClaimsPrincipal user, MedoraDbContext db, AuditService audit)
    {
        var uid = user.UserId();
        // A doctor may only see the history of patients who have (or had) an appointment with them.
        var related = await db.Appointments.AnyAsync(a => a.PatientId == patientId && a.Doctor.UserId == uid);
        if (!related) return ApiResults.Forbidden("You can only view records of your own patients.");
        var records = await db.MedicalRecords.AsNoTracking()
            .Join(WithDetails(db).AsNoTracking(), m => m.AppointmentId, a => a.Id, (m, a) => new { m, a })
            .Where(x => x.m.PatientId == patientId).OrderByDescending(x => x.a.StartAt).ToListAsync();
        audit.Add(uid, "MedicalRecord.History", nameof(Patient), patientId.ToString());
        await db.SaveChangesAsync();
        // Continuity of care: the clinical summary of every visit is shared, but a doctor's confidential private notes
        // are returned only to the doctor who wrote them (decision D21).
        return Results.Ok(records.Select(x => x.a.Doctor.UserId == uid ? ToRecordDto(x.m, x.a) : ToRecordDto(x.m, x.a) with { Notes = null }));
    }

    // ---------- helpers ----------

    internal static void Transition(Appointment a, AppointmentStatus to, Guid by, string note)
    {
        a.StatusHistory.Add(new AppointmentStatusChange { AppointmentId = a.Id, FromStatus = a.Status, ToStatus = to, ChangedByUserId = by, Note = note });
        a.Status = to; a.UpdatedAtUtc = DateTime.UtcNow;
    }

    private static bool PatientMayChange(Appointment a, DateTimeOffset now, ClinicOptions o) =>
        a.Status == AppointmentStatus.Confirmed && a.StartAt - now >= TimeSpan.FromHours(o.PatientChangeCutoffHours);

    private static bool IsSlotConflict(DbUpdateException ex) =>
        ex.InnerException?.Message is { } m && (m.Contains("UX_TimeBlocks_Doctor") || m.Contains("UX_TimeBlocks_Patient"));

    private static string NewReference() => "MED-" + RandomNumberGenerator.GetInt32(100000, 999999);

    private static DateTimeOffset DayStart(DateOnly d) => new(d.ToDateTime(TimeOnly.MinValue), ClinicTime.Offset);

    internal static AppointmentDto ToDto(Appointment a, bool hasRecord, DateTimeOffset now, ClinicOptions o)
    {
        var paid = a.Payments.FirstOrDefault(p => p.Status == PaymentStatus.Succeeded);
        var refunded = a.Payments.FirstOrDefault(p => p.Status == PaymentStatus.Refunded);
        var paymentStatus = paid is not null ? "Paid" : refunded is not null ? "Refunded" : a.Status == AppointmentStatus.Cancelled ? "Not required" : "Pending";
        var shown = paid ?? refunded;
        var online = a.ConsultationType == ConsultationType.Online;
        var window = OnlineConsultationEndpoints.JoinWindow(a, o);
        return new AppointmentDto(a.Id, a.Reference, a.Status.ToString(), ClinicTime.ToClinic(a.StartAt), ClinicTime.ToClinic(a.EndAt), a.Reason,
            a.Channel.ToString(),
            new DoctorRef(a.DoctorId, $"Dr. {a.Doctor.User.FirstName} {a.Doctor.User.LastName}", a.Doctor.Specialization.Name,
                a.Doctor.Specialization.PractitionerTitle, a.Doctor.ConsultationFee),
            new PersonRef(a.PatientId, $"{a.Patient.User.FirstName} {a.Patient.User.LastName}", a.Patient.User.Email, a.Patient.User.PhoneNumber),
            paymentStatus, shown?.Amount, shown?.Method.ToString(), a.CheckedInAt is { } c ? ClinicTime.ToClinic(c) : null, a.CancelReason, hasRecord,
            PatientMayChange(a, now, o),
            a.ConsultationType.ToString(), a.MeetingLinkUpdatedAtUtc is not null,
            online ? window.opens : null, online ? window.closes : null);
    }

    private static MedicalRecordDto ToRecordDto(MedicalRecord r, Appointment a) => new(r.Id, r.AppointmentId, r.Complaint, r.Diagnosis,
        r.Treatment, r.Prescription, r.Notes, r.FollowUpDate, r.UpdatedAtUtc,
        $"Dr. {a.Doctor.User.FirstName} {a.Doctor.User.LastName}", ClinicTime.ToClinic(a.StartAt));
}

public static class Reminders
{
    /// <summary>Reminder text. For online consultations it explains how to join but never contains the meeting link.</summary>
    public static string Text(Appointment a, ClinicOptions o) => a.ConsultationType == ConsultationType.Online
        ? $"Reminder: your online consultation {a.Reference} with Dr. {a.Doctor.User.FirstName} {a.Doctor.User.LastName} is on {ClinicTime.Format(a.StartAt)}. Sign in to Medora and open the appointment to join the Zoom meeting from {o.OnlineJoinOpensMinutesBefore} minutes before. – Medora, Ganesa Meds"
        : $"Reminder: your appointment {a.Reference} with Dr. {a.Doctor.User.FirstName} {a.Doctor.User.LastName} is on {ClinicTime.Format(a.StartAt)}. Please arrive 10 minutes early. – Medora, Ganesa Meds";
}
