using Medora.Api.Domain;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Medora.Api.Data;

public class MedoraDbContext(DbContextOptions<MedoraDbContext> options, IDataProtectionProvider dataProtection)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<Specialization> Specializations => Set<Specialization>();
    public DbSet<Doctor> Doctors => Set<Doctor>();
    public DbSet<DoctorSession> DoctorSessions => Set<DoctorSession>();
    public DbSet<DoctorLeave> DoctorLeaves => Set<DoctorLeave>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<AppointmentTimeBlock> AppointmentTimeBlocks => Set<AppointmentTimeBlock>();
    public DbSet<AppointmentStatusChange> AppointmentStatusHistory => Set<AppointmentStatusChange>();
    public DbSet<AppointmentMeetingLink> AppointmentMeetingLinks => Set<AppointmentMeetingLink>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<MedicalRecord> MedicalRecords => Set<MedicalRecord>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<OutboundMessage> OutboundMessages => Set<OutboundMessage>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // Application-level encryption for sensitive text (decision D9). Ciphertext is stored; plaintext never hits the DB.
        var protector = dataProtection.CreateProtector("Medora.SensitiveData.v1");
        var encrypted = new ValueConverter<string?, string?>(
            v => v == null ? null : protector.Protect(v),
            v => v == null ? null : protector.Unprotect(v));

        b.Entity<AppUser>(e =>
        {
            e.Property(x => x.FirstName).HasMaxLength(100).IsRequired();
            e.Property(x => x.LastName).HasMaxLength(100).IsRequired();
        });

        b.Entity<Patient>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne(x => x.User).WithOne().HasForeignKey<Patient>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Nic).HasConversion(encrypted).HasMaxLength(1000);
            e.Property(x => x.Gender).HasMaxLength(20);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.EmergencyContact).HasMaxLength(150);
        });

        b.Entity<Specialization>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.PractitionerTitle).HasMaxLength(100).IsRequired();
            e.Property(x => x.IconKey).HasMaxLength(40);
            e.HasIndex(x => x.Name).IsUnique();
            // Reference data only (no personal data) — seeded through migrations so it is repeatable.
            e.HasData(
                new Specialization { Id = 1, Name = "General Medicine", PractitionerTitle = "General Physician", IconKey = "heart" },
                new Specialization { Id = 2, Name = "Cardiology", PractitionerTitle = "Cardiologist", IconKey = "pulse" },
                new Specialization { Id = 3, Name = "Dermatology", PractitionerTitle = "Dermatologist", IconKey = "drop" },
                new Specialization { Id = 4, Name = "Pediatrics", PractitionerTitle = "Pediatrician", IconKey = "child" });
        });

        b.Entity<Doctor>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne(x => x.User).WithOne().HasForeignKey<Doctor>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Specialization).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Qualifications).HasMaxLength(200);
            e.Property(x => x.Bio).HasMaxLength(1000);
            e.Property(x => x.Room).HasMaxLength(30);
            e.Property(x => x.ConsultationFee).HasPrecision(10, 2);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Doctors_Fee", "[ConsultationFee] >= 0");
                t.HasCheckConstraint("CK_Doctors_Experience", "[YearsExperience] BETWEEN 0 AND 70");
            });
        });

        b.Entity<DoctorSession>(e =>
        {
            e.HasIndex(x => new { x.DoctorId, x.DayOfWeek });
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_DoctorSessions_Day", "[DayOfWeek] BETWEEN 0 AND 6");
                t.HasCheckConstraint("CK_DoctorSessions_Time", "[StartTime] < [EndTime]");
                t.HasCheckConstraint("CK_DoctorSessions_Slot", "[SlotMinutes] IN (15, 30, 45, 60)");
                t.HasCheckConstraint("CK_DoctorSessions_Effective", "[EffectiveTo] IS NULL OR [EffectiveTo] >= [EffectiveFrom]");
                t.HasTrigger("TR_DoctorSessions_NoOverlap");
            });
        });

        b.Entity<DoctorLeave>(e =>
        {
            e.Property(x => x.StartAt).HasColumnType("datetimeoffset(0)");
            e.Property(x => x.EndAt).HasColumnType("datetimeoffset(0)");
            e.Property(x => x.Reason).HasMaxLength(200);
            e.HasIndex(x => new { x.DoctorId, x.StartAt });
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_DoctorLeaves_Time", "[StartAt] < [EndAt]");
                t.HasTrigger("TR_DoctorLeaves_NoOverlap");
            });
        });

        b.Entity<Appointment>(e =>
        {
            e.Property(x => x.Reference).HasMaxLength(20).IsRequired();
            e.HasIndex(x => x.Reference).IsUnique();
            e.Property(x => x.StartAt).HasColumnType("datetimeoffset(0)");
            e.Property(x => x.EndAt).HasColumnType("datetimeoffset(0)");
            e.Property(x => x.CheckedInAt).HasColumnType("datetimeoffset(0)");
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
            // Existing rows become 'InPerson' through the migration's column default (decision D17).
            e.Property(x => x.ConsultationType).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.CancelReason).HasMaxLength(500);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne(x => x.Patient).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Doctor).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.RescheduledFrom).WithMany().HasForeignKey(x => x.RescheduledFromId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.DoctorId, x.StartAt });
            e.HasIndex(x => new { x.PatientId, x.StartAt });
            e.HasIndex(x => x.Status);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Appointments_Time", "[StartAt] < [EndAt]");
                // Times must sit on the 15-minute grid so the time-block table can guarantee no overlaps.
                t.HasCheckConstraint("CK_Appointments_Grid",
                    "DATEPART(minute, [StartAt]) % 15 = 0 AND DATEPART(second, [StartAt]) = 0 AND " +
                    "DATEPART(minute, [EndAt]) % 15 = 0 AND DATEPART(second, [EndAt]) = 0");
                t.HasCheckConstraint("CK_Appointments_Status",
                    "[Status] IN ('Confirmed','CheckedIn','Completed','Cancelled','NoShow')");
                t.HasCheckConstraint("CK_Appointments_ConsultationType", "[ConsultationType] IN ('InPerson','Online')");
                // Online consultations never use physical check-in (decision D17).
                t.HasCheckConstraint("CK_Appointments_OnlineNoCheckIn",
                    "[ConsultationType] = 'InPerson' OR ([Status] <> 'CheckedIn' AND [CheckedInAt] IS NULL)");
            });
        });

        // External meeting link (decision D17): encrypted at rest, one per appointment, removed with the appointment.
        // Deliberately no navigation from Appointment, so appointment queries can never load it by accident.
        b.Entity<AppointmentMeetingLink>(e =>
        {
            e.ToTable("AppointmentMeetingLinks");
            e.HasKey(x => x.AppointmentId);
            e.Property(x => x.AppointmentId).ValueGeneratedNever();
            e.Property(x => x.Url).HasConversion((ValueConverter)encrypted).HasMaxLength(2000).IsRequired();
            e.HasOne<Appointment>().WithOne().HasForeignKey<AppointmentMeetingLink>(x => x.AppointmentId).OnDelete(DeleteBehavior.Cascade);
        });

        // Decision T1: one row per 15-minute block of every *active* appointment.
        // Unique (DoctorId, BlockStart) => no doctor can have overlapping appointments.
        // Unique (PatientId, BlockStart) => no patient can be in two places at once.
        b.Entity<AppointmentTimeBlock>(e =>
        {
            e.Property(x => x.BlockStart).HasColumnType("datetimeoffset(0)");
            e.HasIndex(x => new { x.DoctorId, x.BlockStart }).IsUnique().HasDatabaseName("UX_TimeBlocks_Doctor");
            e.HasIndex(x => new { x.PatientId, x.BlockStart }).IsUnique().HasDatabaseName("UX_TimeBlocks_Patient");
            e.HasOne<Appointment>().WithMany(a => a.TimeBlocks).HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Doctor>().WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AppointmentStatusChange>(e =>
        {
            e.ToTable("AppointmentStatusHistory");
            e.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasOne<Appointment>().WithMany(a => a.StatusHistory).HasForeignKey(x => x.AppointmentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Payment>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(10, 2);
            e.Property(x => x.Currency).HasMaxLength(3).IsFixedLength();
            e.Property(x => x.Method).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.TransactionReference).HasMaxLength(40).IsRequired();
            e.HasIndex(x => x.TransactionReference).IsUnique();
            // Duplicate-payment prevention (D4): at most one successful payment per appointment.
            e.HasIndex(x => x.AppointmentId).IsUnique().HasFilter("[Status] = 'Succeeded'").HasDatabaseName("UX_Payments_OneSucceeded");
            e.HasOne(x => x.Appointment).WithMany(a => a.Payments).OnDelete(DeleteBehavior.Restrict);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Payments_Amount", "[Amount] > 0");
                t.HasCheckConstraint("CK_Payments_Currency", "[Currency] = 'LKR'");
                t.HasCheckConstraint("CK_Payments_Status", "[Status] IN ('Pending','Succeeded','Failed','Cancelled','Refunded')");
            });
        });

        b.Entity<MedicalRecord>(e =>
        {
            e.HasIndex(x => x.AppointmentId).IsUnique();
            e.HasIndex(x => x.PatientId);
            e.HasOne(x => x.Appointment).WithOne().HasForeignKey<MedicalRecord>(x => x.AppointmentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Patient>().WithMany().HasForeignKey(x => x.PatientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Doctor>().WithMany().HasForeignKey(x => x.DoctorId).OnDelete(DeleteBehavior.Restrict);
            foreach (var p in new[] { nameof(MedicalRecord.Complaint), nameof(MedicalRecord.Diagnosis), nameof(MedicalRecord.Treatment),
                                      nameof(MedicalRecord.Prescription), nameof(MedicalRecord.Notes) })
                e.Property<string?>(p).HasConversion(encrypted);
        });

        b.Entity<Notification>(e =>
        {
            e.Property(x => x.Type).HasMaxLength(40);
            e.Property(x => x.Title).HasMaxLength(150);
            e.Property(x => x.Message).HasMaxLength(1000);
            e.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAtUtc });
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<OutboundMessage>(e =>
        {
            e.Property(x => x.Channel).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Recipient).HasMaxLength(256);
            e.Property(x => x.Subject).HasMaxLength(200);
            e.Property(x => x.Body).HasMaxLength(2000);
            e.Property(x => x.Provider).HasMaxLength(30);
            e.Property(x => x.ReminderKey).HasMaxLength(100);
            // Idempotent reminders: the same reminder (appointment + offset + channel) can only be logged once.
            e.HasIndex(x => x.ReminderKey).IsUnique().HasFilter("[ReminderKey] IS NOT NULL");
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(x => x.Action).HasMaxLength(60);
            e.Property(x => x.EntityType).HasMaxLength(60);
            e.Property(x => x.EntityId).HasMaxLength(60);
            e.Property(x => x.IpAddress).HasMaxLength(45);
            e.HasIndex(x => x.AtUtc);
        });

        // Roles are fixed reference data (exactly three; "Admin" is the renamed Receptionist role, same ID — decision D15).
        // Fixed IDs keep the seed idempotent. Never add a fourth role or a superuser.
        b.Entity<IdentityRole<Guid>>().HasData(
            Role("7a1f0d3e-0000-4000-8000-000000000001", Domain.Roles.Patient),
            Role("7a1f0d3e-0000-4000-8000-000000000002", Domain.Roles.Doctor),
            Role("7a1f0d3e-0000-4000-8000-000000000003", Domain.Roles.Admin));
    }

    private static IdentityRole<Guid> Role(string id, string name) => new()
    {
        Id = Guid.Parse(id), Name = name, NormalizedName = name.ToUpperInvariant(), ConcurrencyStamp = id
    };
}
