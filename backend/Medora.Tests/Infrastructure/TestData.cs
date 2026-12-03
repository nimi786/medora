using Medora.Api.Data;
using Medora.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Medora.Tests.Infrastructure;

/// <summary>
/// Creates FICTIONAL, uniquely named test records and removes only the rows it created (no database resets).
/// Every mutation first re-verifies that the connected database is MedoraTest.
/// </summary>
public sealed class TestData(MedoraApiFactory factory) : IAsyncDisposable
{
    private readonly List<Guid> _users = [];
    private readonly List<string> _emails = [];
    public static readonly TimeSpan Colombo = TimeSpan.FromHours(5.5);
    public const string Password = "Test-Pass-1234"; // fictional test-only password, MedoraTest only

    /// <summary>A clinic-local (+05:30) time on the 15-minute grid, far in the future so it never clashes with real data.</summary>
    public static DateTimeOffset At(int dayOffset, int hour, int minute = 0) =>
        new(DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Unspecified)
                .AddDays(400 + dayOffset).AddHours(hour).AddMinutes(minute), Colombo);

    public static string NewEmail(string kind) => $"{kind}.{Guid.NewGuid():N}@test.medora.invalid";

    public void TrackEmail(string email) => _emails.Add(email);

    private async Task<MedoraDbContext> DbAsync()
    {
        var db = factory.CreateDbContext();
        await MedoraApiFactory.AssertTestDatabaseAsync(db);
        return db;
    }

    public async Task<Doctor> CreateDoctorAsync(bool withAllDaySessions = false, decimal fee = 2500m)
    {
        await using var db = await DbAsync();
        var user = NewUser("doctor");
        var doctor = new Doctor { User = user, SpecializationId = 1, Qualifications = "MBBS (Test)", YearsExperience = 5, ConsultationFee = fee };
        db.Doctors.Add(doctor);
        await db.SaveChangesAsync();
        _users.Add(user.Id);
        if (withAllDaySessions)
        {
            // 00:00–23:45 every day with 15-minute slots, so there are always bookable slots later today.
            for (var d = DayOfWeek.Sunday; d <= DayOfWeek.Saturday; d++)
                db.DoctorSessions.Add(new DoctorSession { DoctorId = doctor.Id, DayOfWeek = d, StartTime = new(0, 0), EndTime = new(23, 45), SlotMinutes = 15, EffectiveFrom = DateOnly.FromDateTime(DateTime.Today.AddDays(-1)) });
            await db.SaveChangesAsync();
        }
        return doctor;
    }

    public async Task<Patient> CreatePatientAsync()
    {
        await using var db = await DbAsync();
        var user = NewUser("patient");
        var patient = new Patient { User = user };
        db.Patients.Add(patient);
        await db.SaveChangesAsync();
        _users.Add(user.Id);
        return patient;
    }

    /// <summary>Creates a confirmed, active user with a password and role, plus the matching profile.</summary>
    public async Task<(AppUser user, int profileId)> CreateAccountAsync(string role, bool confirmed = true, bool withAllDaySessions = false)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var db = scope.ServiceProvider.GetRequiredService<MedoraDbContext>();
        await MedoraApiFactory.AssertTestDatabaseAsync(db);
        var email = NewEmail(role.ToLowerInvariant());
        var user = new AppUser { UserName = email, Email = email, FirstName = "Test", LastName = role, EmailConfirmed = confirmed, PhoneNumber = "+94770000000" };
        var r = await users.CreateAsync(user, Password);
        if (!r.Succeeded) throw new InvalidOperationException(string.Join(";", r.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, role);
        _users.Add(user.Id);
        var profileId = 0;
        if (role == Roles.Patient) { var p = new Patient { UserId = user.Id }; db.Patients.Add(p); await db.SaveChangesAsync(); profileId = p.Id; }
        if (role == Roles.Doctor)
        {
            var d = new Doctor { UserId = user.Id, SpecializationId = 1, Qualifications = "MBBS (Test)", YearsExperience = 3, ConsultationFee = 2000m };
            db.Doctors.Add(d); await db.SaveChangesAsync(); profileId = d.Id;
            if (withAllDaySessions)
            {
                for (var day = DayOfWeek.Sunday; day <= DayOfWeek.Saturday; day++)
                    db.DoctorSessions.Add(new DoctorSession { DoctorId = d.Id, DayOfWeek = day, StartTime = new(0, 0), EndTime = new(23, 45), SlotMinutes = 15, EffectiveFrom = DateOnly.FromDateTime(DateTime.Today.AddDays(-1)) });
                await db.SaveChangesAsync();
            }
        }
        return (user, profileId);
    }

    public static Appointment NewAppointment(int doctorId, int patientId, DateTimeOffset start, int minutes = 30)
    {
        var a = new Appointment
        {
            Reference = "T-" + Guid.NewGuid().ToString("N")[..16],
            DoctorId = doctorId, PatientId = patientId,
            StartAt = start, EndAt = start.AddMinutes(minutes),
            Channel = BookingChannel.Online, BookedByUserId = Guid.Empty
        };
        a.OccupyTimeBlocks();
        return a;
    }

    private static AppUser NewUser(string kind)
    {
        var id = Guid.NewGuid();
        var email = $"{kind}.{id:N}@test.medora.invalid";
        return new AppUser
        {
            Id = id, UserName = email, NormalizedUserName = email.ToUpperInvariant(),
            Email = email, NormalizedEmail = email.ToUpperInvariant(),
            FirstName = "Test", LastName = kind, SecurityStamp = Guid.NewGuid().ToString()
        };
    }

    public async ValueTask DisposeAsync()
    {
        await using var db = await DbAsync();
        if (_emails.Count > 0)
        {
            var normalized = _emails.Select(e => e.ToUpperInvariant()).ToList();
            _users.AddRange(await db.Users.Where(u => normalized.Contains(u.NormalizedEmail!)).Select(u => u.Id).ToListAsync());
        }
        var doctorIds = await db.Doctors.Where(d => _users.Contains(d.UserId)).Select(d => d.Id).ToListAsync();
        var patientIds = await db.Patients.Where(p => _users.Contains(p.UserId)).Select(p => p.Id).ToListAsync();
        var emails = await db.Users.Where(u => _users.Contains(u.Id)).Select(u => u.Email!).ToListAsync();
        var apptIds = await db.Appointments.Where(a => doctorIds.Contains(a.DoctorId) || patientIds.Contains(a.PatientId)).Select(a => a.Id).ToListAsync();

        // Delete in dependency order. Only this test's own rows are affected.
        await db.MedicalRecords.Where(m => apptIds.Contains(m.AppointmentId)).ExecuteDeleteAsync();
        await db.Payments.Where(p => apptIds.Contains(p.AppointmentId)).ExecuteDeleteAsync();
        await db.Notifications.Where(n => _users.Contains(n.UserId)).ExecuteDeleteAsync();
        await db.OutboundMessages.Where(m => emails.Contains(m.Recipient) || (m.AppointmentId != null && apptIds.Contains(m.AppointmentId.Value))).ExecuteDeleteAsync();
        await db.AuditLogs.Where(l => l.UserId != null && _users.Contains(l.UserId.Value)).ExecuteDeleteAsync();
        await db.Appointments.Where(a => apptIds.Contains(a.Id)).ExecuteDeleteAsync();
        await db.DoctorSessions.Where(s => doctorIds.Contains(s.DoctorId)).ExecuteDeleteAsync();
        await db.DoctorLeaves.Where(l => doctorIds.Contains(l.DoctorId)).ExecuteDeleteAsync();
        await db.Doctors.Where(d => doctorIds.Contains(d.Id)).ExecuteDeleteAsync();
        await db.Patients.Where(p => patientIds.Contains(p.Id)).ExecuteDeleteAsync();
        await db.Users.Where(u => _users.Contains(u.Id)).ExecuteDeleteAsync();
    }
}
