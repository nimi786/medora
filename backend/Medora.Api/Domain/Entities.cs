using Microsoft.AspNetCore.Identity;

namespace Medora.Api.Domain;

/// <summary>
/// The three roles (decisions D6 and D15). "Admin" is the former Receptionist role, renamed in place (same role ID,
/// same permissions). It is NOT a superuser: it never reads medical notes and cannot manage other Admin accounts.
/// </summary>
public static class Roles
{
    public const string Patient = "Patient";
    public const string Doctor = "Doctor";
    public const string Admin = "Admin";
}

public enum AppointmentStatus { Confirmed, CheckedIn, Completed, Cancelled, NoShow }
/// <summary>How an appointment was booked. "Reception" (booked at the clinic desk by an Admin) is a stored value and is kept unchanged (decision D15).</summary>
public enum BookingChannel { Online, Reception }
/// <summary>
/// How the consultation takes place (decision D17). Existing appointments are InPerson. Online means an EXTERNAL Zoom
/// meeting link entered by the assigned doctor or an Admin — Medora does not host or embed video.
/// </summary>
public enum ConsultationType { InPerson, Online }
public enum PaymentStatus { Pending, Succeeded, Failed, Cancelled, Refunded }
public enum PaymentMethod { SimulatedCard, Cash }
public enum MessageChannel { Email, Sms }
public enum MessageStatus { Queued, Sent, Failed }

public class AppUser : IdentityUser<Guid>
{
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    /// <summary>Deactivated users lose access, including existing sessions (security stamp is rotated).</summary>
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class Patient
{
    public int Id { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    /// <summary>National ID card number — encrypted at application level (decision D9). Optional: minimise collection.</summary>
    public string? Nic { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public string? Gender { get; set; }
    public string? Address { get; set; }
    public string? EmergencyContact { get; set; }
}

public class Specialization
{
    public int Id { get; set; }
    public string Name { get; set; } = "";              // e.g. "General Medicine"
    public string PractitionerTitle { get; set; } = ""; // e.g. "General Physician"
    public string IconKey { get; set; } = "";
}

public class Doctor
{
    public int Id { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public int SpecializationId { get; set; }
    public Specialization Specialization { get; set; } = null!;
    public string Qualifications { get; set; } = "";
    public int YearsExperience { get; set; }
    public decimal ConsultationFee { get; set; }  // LKR
    public string? Bio { get; set; }
    public string? Room { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>A recurring weekly availability window. Overlaps are rejected by a database trigger (decision T2).</summary>
public class DoctorSession
{
    public int Id { get; set; }
    public int DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int SlotMinutes { get; set; } = 30;
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
}

public class DoctorLeave
{
    public int Id { get; set; }
    public int DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    public string? Reason { get; set; }
}

public class Appointment
{
    /// <summary>Granularity of the overlap-protection blocks (decision T1).</summary>
    public const int BlockMinutes = 15;

    public int Id { get; set; }
    public string Reference { get; set; } = "";   // MED-xxxx
    public int PatientId { get; set; }
    public Patient Patient { get; set; } = null!;
    public int DoctorId { get; set; }
    public Doctor Doctor { get; set; } = null!;
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    public AppointmentStatus Status { get; set; } = AppointmentStatus.Confirmed;
    public string? Reason { get; set; }
    public BookingChannel Channel { get; set; }
    public ConsultationType ConsultationType { get; set; } = ConsultationType.InPerson;
    /// <summary>
    /// When the external meeting link was last set (null = no link). Non-sensitive metadata only: the link itself is
    /// stored encrypted in <see cref="AppointmentMeetingLink"/>, which list and report queries never load.
    /// </summary>
    public DateTime? MeetingLinkUpdatedAtUtc { get; set; }
    public Guid BookedByUserId { get; set; }
    public int? RescheduledFromId { get; set; }
    public Appointment? RescheduledFrom { get; set; }
    public string? CancelReason { get; set; }
    public DateTimeOffset? CheckedInAt { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public byte[] RowVersion { get; set; } = [];

    public List<AppointmentTimeBlock> TimeBlocks { get; set; } = [];
    public List<AppointmentStatusChange> StatusHistory { get; set; } = [];
    public List<Payment> Payments { get; set; } = [];

    /// <summary>
    /// Creates one block per 15 minutes of the appointment. The unique indexes on
    /// (DoctorId, BlockStart) and (PatientId, BlockStart) make any overlapping booking fail in the database.
    /// </summary>
    public void OccupyTimeBlocks()
    {
        if (EndAt <= StartAt) throw new InvalidOperationException("Appointment end must be after start.");
        TimeBlocks.Clear();
        for (var t = StartAt; t < EndAt; t = t.AddMinutes(BlockMinutes))
            TimeBlocks.Add(new AppointmentTimeBlock { DoctorId = DoctorId, PatientId = PatientId, BlockStart = t });
    }
}

/// <summary>
/// The external Zoom meeting link of one online appointment (decision D17). The URL is encrypted at rest and is only
/// returned to the patient and the assigned doctor through the join endpoint during the join window (and to the
/// assigned doctor for editing). It never appears in lists, reports, CSV exports, notifications, emails or logs.
/// It is deleted when the appointment is completed, cancelled or marked as no-show (data minimisation).
/// </summary>
public class AppointmentMeetingLink
{
    public int AppointmentId { get; set; }
    public string Url { get; set; } = "";
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid UpdatedByUserId { get; set; }
}

public class AppointmentTimeBlock
{
    public long Id { get; set; }
    public int AppointmentId { get; set; }
    public int DoctorId { get; set; }
    public int PatientId { get; set; }
    public DateTimeOffset BlockStart { get; set; }
}

public class AppointmentStatusChange
{
    public long Id { get; set; }
    public int AppointmentId { get; set; }
    public AppointmentStatus? FromStatus { get; set; }
    public AppointmentStatus ToStatus { get; set; }
    public Guid ChangedByUserId { get; set; }
    public DateTime ChangedAtUtc { get; set; } = DateTime.UtcNow;
    public string? Note { get; set; }
}

public class Payment
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "LKR";
    public PaymentMethod Method { get; set; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
    public string TransactionReference { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAtUtc { get; set; }
    public Guid? RecordedByUserId { get; set; }
}

/// <summary>Clinical record for one appointment. Text fields are encrypted; Admins never receive them.</summary>
public class MedicalRecord
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public Appointment Appointment { get; set; } = null!;
    public int PatientId { get; set; }
    public int DoctorId { get; set; }
    public string? Complaint { get; set; }
    public string? Diagnosis { get; set; }
    public string? Treatment { get; set; }
    public string? Prescription { get; set; }
    public string? Notes { get; set; }
    public DateOnly? FollowUpDate { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class Notification
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public string Type { get; set; } = "";
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public int? AppointmentId { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>Log of simulated email/SMS deliveries (decision D5). Provider is always "Simulated" in this project.</summary>
public class OutboundMessage
{
    public long Id { get; set; }
    public MessageChannel Channel { get; set; }
    public string Recipient { get; set; } = "";
    public string? Subject { get; set; }
    public string Body { get; set; } = "";
    public MessageStatus Status { get; set; } = MessageStatus.Queued;
    public string Provider { get; set; } = "Simulated";
    public int? AppointmentId { get; set; }
    public string? ReminderKey { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? SentAtUtc { get; set; }
}

public class AuditLog
{
    public long Id { get; set; }
    public Guid? UserId { get; set; }
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string? EntityId { get; set; }
    public DateTime AtUtc { get; set; } = DateTime.UtcNow;
    public string? IpAddress { get; set; }
}
