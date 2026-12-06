using Medora.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Medora.Api.Data;

/// <summary>
/// Idempotent FICTIONAL demo data (Phase 9). Safe to run any number of times:
/// - accounts are matched by email and never duplicated; existing passwords are never overwritten;
/// - doctor sessions are created only if the doctor has none;
/// - demo appointments are created only if the doctor has no appointments, and always relative to "today",
///   so they stay valid on the demonstration day.
/// The shared demo password comes from configuration (.NET user-secrets "DemoData:Password"), never from source code.
/// </summary>
public class DemoDataSeeder(MedoraDbContext db, UserManager<AppUser> users, ILogger<DemoDataSeeder> log)
{
    public const string Domain = "medora.example"; // reserved example domain (RFC 2606) — no real mailbox

    private record DoctorSeed(string First, string Last, int SpecializationId, string Qualifications, int Years, decimal Fee, string Room, string Bio);

    private static readonly DoctorSeed[] DemoDoctors =
    [
        new("Kasun", "Fernando", 1, "MBBS, MD", 8, 2500m, "Room 1", "General physician focusing on family and preventive care."),
        new("Shalini", "Perera", 2, "MBBS, MD Cardiology", 12, 3500m, "Room 2", "Consultant cardiologist."),
        new("Arjun", "Kumar", 3, "MBBS, MD Dermatology", 6, 3000m, "Room 3", "Dermatologist for skin, hair and nail conditions."),
        new("Nadeesha", "Wijesinghe", 4, "MBBS, DCH, MD Paediatrics", 10, 2800m, "Room 4", "Consultant paediatrician."),
    ];

    public async Task SeedAsync(string password, bool includeAppointments, CancellationToken ct = default)
    {
        // Fail safe: if the RenameReceptionistRoleToAdmin migration has not been applied yet, stop with a clear message
        // instead of creating or assigning anything (the role is renamed by the migration, never created here).
        if (!await db.Roles.AnyAsync(r => r.NormalizedName == "ADMIN", ct))
            throw new InvalidOperationException("The Admin role does not exist yet. Apply the database migrations first " +
                "(dotnet tool run dotnet-ef database update --project backend/Medora.Api), then start the API again.");

        // Clinic Admin (formerly Receptionist; accounts are seeded — decisions D6, D15). The email is kept unchanged.
        await EnsureUserAsync($"reception@{Domain}", "Dilani", "Jayasinghe", "+94770000001", Roles.Admin, password);

        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(5.5)).DateTime);
        var doctors = new List<Doctor>();
        foreach (var s in DemoDoctors)
        {
            var u = await EnsureUserAsync($"{s.First.ToLowerInvariant()}.{s.Last.ToLowerInvariant()}@{Domain}", s.First, s.Last, null, Roles.Doctor, password);
            var doctor = await db.Doctors.FirstOrDefaultAsync(d => d.UserId == u.Id, ct);
            if (doctor is null)
            {
                doctor = new Doctor { UserId = u.Id, SpecializationId = s.SpecializationId, Qualifications = s.Qualifications, YearsExperience = s.Years, ConsultationFee = s.Fee, Room = s.Room, Bio = s.Bio };
                db.Doctors.Add(doctor);
                await db.SaveChangesAsync(ct);
            }
            if (!await db.DoctorSessions.AnyAsync(x => x.DoctorId == doctor.Id, ct))
            {
                // Mon–Fri 09:00–12:00 and 14:00–16:00, Sat 09:00–12:00 (fictional clinic hours), 30-minute slots
                for (var day = DayOfWeek.Monday; day <= DayOfWeek.Saturday; day++)
                {
                    db.DoctorSessions.Add(new DoctorSession { DoctorId = doctor.Id, DayOfWeek = day, StartTime = new(9, 0), EndTime = new(12, 0), SlotMinutes = 30, EffectiveFrom = today.AddDays(-30) });
                    if (day != DayOfWeek.Saturday)
                        db.DoctorSessions.Add(new DoctorSession { DoctorId = doctor.Id, DayOfWeek = day, StartTime = new(14, 0), EndTime = new(16, 0), SlotMinutes = 30, EffectiveFrom = today.AddDays(-30) });
                }
                await db.SaveChangesAsync(ct);
            }
            doctors.Add(doctor);
        }

        var nimal = await EnsurePatientAsync($"nimal.raj@{Domain}", "Nimal", "Raj", "+94771234567", password);
        var amaya = await EnsurePatientAsync($"amaya.silva@{Domain}", "Amaya", "Silva", "+94779876543", password);

        if (includeAppointments) await SeedAppointmentsAsync(doctors, nimal, amaya, today, ct);
        log.LogInformation("Demo data ensured (fictional accounts @{Domain}).", Domain);
    }

    private async Task SeedAppointmentsAsync(List<Doctor> doctors, Patient nimal, Patient amaya, DateOnly today, CancellationToken ct)
    {
        var kasun = doctors[0];
        if (await db.Appointments.AnyAsync(a => a.DoctorId == kasun.Id, ct)) return;
        var adminId = (await users.FindByEmailAsync($"reception@{Domain}"))!.Id;

        // Next working days relative to today (Sunday has no sessions).
        DateOnly NextWorkday(DateOnly d) { do d = d.AddDays(1); while (d.DayOfWeek == DayOfWeek.Sunday); return d; }
        DateOnly PrevWorkday(DateOnly d) { do d = d.AddDays(-1); while (d.DayOfWeek == DayOfWeek.Sunday); return d; }
        DateTimeOffset At(DateOnly d, int h, int m = 0) => new(d.ToDateTime(new TimeOnly(h, m)), TimeSpan.FromHours(5.5));

        var past = PrevWorkday(today);
        var next1 = NextWorkday(today);
        var next2 = NextWorkday(next1);

        var completed = Make(kasun, nimal, At(past, 10, 0), AppointmentStatus.Completed, adminId, "Fever and sore throat");
        completed.Payments.Add(new Payment { Amount = kasun.ConsultationFee, Method = PaymentMethod.Cash, Status = PaymentStatus.Succeeded, TransactionReference = "CASH-DEMO-0001", PaidAtUtc = DateTime.UtcNow.AddDays(-1), RecordedByUserId = adminId });
        Make(kasun, nimal, At(next1, 10, 30), AppointmentStatus.Confirmed, adminId, "Follow-up review");
        Make(doctors[1], nimal, At(next2, 11, 0), AppointmentStatus.Confirmed, adminId, "Chest discomfort on exercise");
        Make(doctors[2], amaya, At(next1, 9, 0), AppointmentStatus.Confirmed, adminId, "Skin rash");
        await db.SaveChangesAsync(ct);

        db.MedicalRecords.Add(new MedicalRecord
        {
            AppointmentId = completed.Id, PatientId = nimal.Id, DoctorId = kasun.Id, Complaint = "Fever (38.2 °C) and sore throat for 2 days.",
            Diagnosis = "Acute viral pharyngitis (fictional demo record).", Treatment = "Rest, fluids, paracetamol as needed.",
            Prescription = "Paracetamol 500 mg, 1–2 tablets every 6 hours when needed (max 8/day).", FollowUpDate = next1,
        });
        await db.SaveChangesAsync(ct);
    }

    private Appointment Make(Doctor d, Patient p, DateTimeOffset start, AppointmentStatus status, Guid by, string reason)
    {
        var a = new Appointment
        {
            Reference = $"MED-{Random.Shared.Next(100000, 999999)}", DoctorId = d.Id, PatientId = p.Id, StartAt = start, EndAt = start.AddMinutes(30),
            Status = status, Reason = reason, Channel = BookingChannel.Reception, BookedByUserId = by,
        };
        a.OccupyTimeBlocks();
        a.StatusHistory.Add(new AppointmentStatusChange { ToStatus = status, ChangedByUserId = by, Note = "Demo data" });
        db.Appointments.Add(a);
        return a;
    }

    private async Task<Patient> EnsurePatientAsync(string email, string first, string last, string phone, string password)
    {
        var u = await EnsureUserAsync(email, first, last, phone, Roles.Patient, password);
        var p = await db.Patients.FirstOrDefaultAsync(x => x.UserId == u.Id);
        if (p is null) { p = new Patient { UserId = u.Id, Gender = null }; db.Patients.Add(p); await db.SaveChangesAsync(); }
        return p;
    }

    private async Task<AppUser> EnsureUserAsync(string email, string first, string last, string? phone, string role, string password)
    {
        var u = await users.FindByEmailAsync(email);
        if (u is null)
        {
            u = new AppUser { UserName = email, Email = email, FirstName = first, LastName = last, PhoneNumber = phone, EmailConfirmed = true };
            var r = await users.CreateAsync(u, password);
            if (!r.Succeeded) throw new InvalidOperationException("Demo user creation failed: " + string.Join("; ", r.Errors.Select(e => e.Description)));
        }
        if (!await users.IsInRoleAsync(u, role)) await users.AddToRoleAsync(u, role);
        return u;
    }
}
