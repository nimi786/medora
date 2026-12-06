using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Security.Claims;
using Medora.Api.Data;
using Medora.Api.Domain;
using Medora.Api.Features.Auth;
using Medora.Api.Features.Scheduling;
using Medora.Api.Infrastructure;
using Medora.Api.Infrastructure.Messaging;
using Medora.Api.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Medora.Api.Features.Directory;

public record SpecializationDto(int Id, string Name, string PractitionerTitle, string IconKey);
public record DoctorSummaryDto(int Id, string Name, string Initials, int SpecializationId, string Specialization, string Title,
    string Qualifications, int YearsExperience, decimal ConsultationFee, string? Room, string? Bio, bool IsActive,
    DateTimeOffset? NextAvailable, bool AvailableOnDate, string? Email, bool InvitationPending, Guid? UserId);
public record SessionDto(int Id, int DayOfWeek, string StartTime, string EndTime, int SlotMinutes);
public record LeaveDto(int Id, DateTimeOffset StartAt, DateTimeOffset EndAt, string? Reason);
public record PatientDto(int Id, Guid UserId, string FirstName, string LastName, string Email, string? Phone, DateOnly? DateOfBirth,
    string? Gender, string? Address, string? EmergencyContact, string? Nic, bool IsActive, bool EmailConfirmed);

/// <summary>Doctor profile data for create (invitation) and edit. Deliberately has NO password field: the Admin never sets a doctor's password.</summary>
public class DoctorUpsertRequest
{
    [Required, MaxLength(100)] public string FirstName { get; set; } = "";
    [Required, MaxLength(100)] public string LastName { get; set; } = "";
    [EmailAddress, MaxLength(256)] public string? Email { get; set; }   // required on create only
    [Phone, MaxLength(20)] public string? Phone { get; set; }
    [Range(1, int.MaxValue)] public int SpecializationId { get; set; }
    [Required, MaxLength(200)] public string Qualifications { get; set; } = "";
    [Range(0, 70)] public int YearsExperience { get; set; }
    [Range(0, 1_000_000)] public decimal ConsultationFee { get; set; }
    [MaxLength(30)] public string? Room { get; set; }
    [MaxLength(1000)] public string? Bio { get; set; }
}
public class SessionInput
{
    [Range(0, 6)] public int DayOfWeek { get; set; }
    [Required] public string StartTime { get; set; } = "";
    [Required] public string EndTime { get; set; } = "";
    [Range(15, 60)] public int SlotMinutes { get; set; } = 30;
}
public class LeaveRequest
{
    public DateTimeOffset StartAt { get; set; }
    public DateTimeOffset EndAt { get; set; }
    [MaxLength(200)] public string? Reason { get; set; }
}
public class PatientUpsertRequest
{
    [Required, MaxLength(100)] public string FirstName { get; set; } = "";
    [Required, MaxLength(100)] public string LastName { get; set; } = "";
    [EmailAddress, MaxLength(256)] public string? Email { get; set; } // create only (Admin)
    [Phone, MaxLength(20)] public string? Phone { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    [MaxLength(20)] public string? Gender { get; set; }
    [MaxLength(300)] public string? Address { get; set; }
    [MaxLength(150)] public string? EmergencyContact { get; set; }
    [RegularExpression(@"^(\d{9}[VvXx]|\d{12})$", ErrorMessage = "Enter a valid Sri Lankan NIC (e.g. 199012345678 or 901234567V).")]
    public string? Nic { get; set; }
}

public static class DirectoryEndpoints
{
    public static void MapDirectoryEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/specializations", async (MedoraDbContext db) =>
            Results.Ok(await db.Specializations.AsNoTracking().OrderBy(s => s.Id)
                .Select(s => new SpecializationDto(s.Id, s.Name, s.PractitionerTitle, s.IconKey)).ToListAsync())).WithTags("Doctors");

        var d = api.MapGroup("/doctors").WithTags("Doctors");
        d.MapGet("", SearchDoctors);
        d.MapGet("/me", MyDoctorProfile).RequireAuthorization(Policies.Doctor);
        d.MapGet("/{id:int}", GetDoctor);
        d.MapGet("/{id:int}/slots", GetSlots);
        d.MapGet("/{id:int}/sessions", GetSessions);
        d.MapPut("/{id:int}/sessions", ReplaceSessions).RequireAuthorization(Policies.Staff);
        d.MapGet("/{id:int}/leaves", GetLeaves).RequireAuthorization(Policies.Staff);
        d.MapPost("/{id:int}/leaves", AddLeave).RequireAuthorization(Policies.Staff);
        d.MapDelete("/{id:int}/leaves/{leaveId:int}", DeleteLeave).RequireAuthorization(Policies.Staff);
        d.MapPost("/invitations", InviteDoctor).RequireAuthorization(Policies.Admin);
        d.MapPost("/{id:int}/invitations/resend", ResendInvitation).RequireAuthorization(Policies.Admin);
        d.MapPut("/{id:int}", UpdateDoctor).RequireAuthorization(Policies.Staff);

        var p = api.MapGroup("/patients").WithTags("Patients");
        p.MapGet("/me", MyPatientProfile).RequireAuthorization(Policies.Patient);
        p.MapPut("/me", UpdateMyPatientProfile).RequireAuthorization(Policies.Patient);
        p.MapGet("", SearchPatients).RequireAuthorization(Policies.Staff);
        p.MapGet("/{id:int}", GetPatient).RequireAuthorization(Policies.Staff);
        p.MapPost("", CreatePatient).RequireAuthorization(Policies.Admin);
        p.MapPut("/{id:int}", UpdatePatient).RequireAuthorization(Policies.Admin);

        var u = api.MapGroup("/users").WithTags("Users").RequireAuthorization(Policies.Admin);
        u.MapPost("/{userId:guid}/deactivate", (Guid userId, ClaimsPrincipal me, UserManager<AppUser> users) => SetActive(userId, false, me, users));
        u.MapPost("/{userId:guid}/activate", (Guid userId, ClaimsPrincipal me, UserManager<AppUser> users) => SetActive(userId, true, me, users));
    }

    // ---------- doctors ----------

    private static IQueryable<Doctor> Doctors(MedoraDbContext db) => db.Doctors.AsNoTracking().Include(x => x.User).Include(x => x.Specialization);

    private static async Task<IResult> SearchDoctors(ClaimsPrincipal user, MedoraDbContext db, SlotService slots,
        string? q, int? specializationId, DateOnly? date, bool? includeInactive)
    {
        var staff = user.IsInRole(Roles.Admin);
        var query = Doctors(db);
        if (!(staff && includeInactive == true)) query = query.Where(x => x.IsActive && x.User.IsActive);
        if (specializationId is { } sid) query = query.Where(x => x.SpecializationId == sid);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            query = query.Where(x => (x.User.FirstName + " " + x.User.LastName).Contains(t) || x.Specialization.Name.Contains(t)
                                     || x.Specialization.PractitionerTitle.Contains(t));
        }
        var doctors = await query.OrderBy(x => x.User.FirstName).ToListAsync();
        var today = DateOnly.FromDateTime(slots.Now.DateTime);
        var result = new List<DoctorSummaryDto>();
        foreach (var doc in doctors)
        {
            var onDate = date is { } dd && (await slots.GetSlotsAsync(doc.Id, dd)).Any(s => s.Available);
            var next = await slots.NextAvailableAsync(doc.Id, date is { } d0 && d0 > today ? d0 : today);
            var pendingInvite = staff && !doc.User.EmailConfirmed;
            result.Add(ToDto(doc, next, date is null || onDate, staff, pendingInvite));
        }
        if (date is not null) result = result.Where(r => r.AvailableOnDate).ToList();
        return Results.Ok(result);
    }

    private static async Task<IResult> GetDoctor(int id, ClaimsPrincipal user, MedoraDbContext db, SlotService slots)
    {
        var doc = await Doctors(db).FirstOrDefaultAsync(x => x.Id == id);
        // A doctor is bookable only when both the profile and the user account are active (same rule as search and booking).
        if (doc is null || (!(doc.IsActive && doc.User.IsActive) && !user.IsInRole(Roles.Admin))) return ApiResults.NotFound("Doctor not found.");
        var next = await slots.NextAvailableAsync(doc.Id, DateOnly.FromDateTime(slots.Now.DateTime));
        var staff = user.IsInRole(Roles.Admin);
        return Results.Ok(ToDto(doc, next, true, staff, staff && !doc.User.EmailConfirmed));
    }

    private static async Task<IResult> MyDoctorProfile(ClaimsPrincipal user, MedoraDbContext db, SlotService slots)
    {
        var doc = await Doctors(db).FirstOrDefaultAsync(x => x.UserId == user.UserId());
        if (doc is null) return ApiResults.NotFound("Doctor profile not found.");
        return Results.Ok(ToDto(doc, await slots.NextAvailableAsync(doc.Id, DateOnly.FromDateTime(slots.Now.DateTime)), true, true, false));
    }

    private static async Task<IResult> GetSlots(int id, DateOnly date, MedoraDbContext db, SlotService slots)
    {
        if (!await db.Doctors.AnyAsync(x => x.Id == id && x.IsActive && x.User.IsActive)) return ApiResults.NotFound("Doctor not found.");
        return Results.Ok(await slots.GetSlotsAsync(id, date));
    }

    private static async Task<IResult> GetSessions(int id, MedoraDbContext db) =>
        Results.Ok((await db.DoctorSessions.AsNoTracking().Where(s => s.DoctorId == id && (s.EffectiveTo == null || s.EffectiveTo >= DateOnly.FromDateTime(DateTime.Today)))
            .OrderBy(s => s.DayOfWeek).ThenBy(s => s.StartTime).ToListAsync())
            .Select(s => new SessionDto(s.Id, (int)s.DayOfWeek, s.StartTime.ToString("HH:mm"), s.EndTime.ToString("HH:mm"), s.SlotMinutes)));

    /// <summary>Doctor (own) or Admin replaces the weekly schedule. Overlaps are rejected by validation AND a DB trigger.</summary>
    private static async Task<IResult> ReplaceSessions(int id, List<SessionInput> input, ClaimsPrincipal user, MedoraDbContext db)
    {
        if (!await CanManageDoctor(id, user, db)) return ApiResults.Forbidden("You can only manage your own schedule.");
        var parsed = new List<DoctorSession>();
        foreach (var s in input)
        {
            if (ApiResults.Validate(s) is { } invalid) return invalid;
            if (!TimeOnly.TryParse(s.StartTime, out var st) || !TimeOnly.TryParse(s.EndTime, out var et) || st >= et)
                return ApiResults.Validation("sessions", "Each session needs a valid start time before its end time.");
            if (s.SlotMinutes is not (15 or 30 or 45 or 60)) return ApiResults.Validation("sessions", "Slot length must be 15, 30, 45 or 60 minutes.");
            if (st.Minute % 15 != 0 || et.Minute % 15 != 0) return ApiResults.Validation("sessions", "Session times must be on the quarter hour.");
            parsed.Add(new DoctorSession { DoctorId = id, DayOfWeek = (DayOfWeek)s.DayOfWeek, StartTime = st, EndTime = et, SlotMinutes = s.SlotMinutes });
        }
        if (parsed.GroupBy(x => x.DayOfWeek).Any(g => g.Any(a => g.Any(b => !ReferenceEquals(a, b) && a.StartTime < b.EndTime && b.StartTime < a.EndTime))))
            return ApiResults.Validation("sessions", "Sessions on the same day must not overlap.");

        // Close current sessions from today and start the new schedule today, so past appointments keep their history.
        var today = DateOnly.FromDateTime(ClinicTime.ToClinic(DateTimeOffset.UtcNow).DateTime);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var current = await db.DoctorSessions.Where(s => s.DoctorId == id && (s.EffectiveTo == null || s.EffectiveTo >= today)).ToListAsync();
        foreach (var s in current)
        {
            if (s.EffectiveFrom >= today) db.DoctorSessions.Remove(s);
            else s.EffectiveTo = today.AddDays(-1);
        }
        await db.SaveChangesAsync();
        foreach (var s in parsed) s.EffectiveFrom = today;
        db.DoctorSessions.AddRange(parsed);
        try { await db.SaveChangesAsync(); await tx.CommitAsync(); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 50001 })
        { return ApiResults.Conflict("Doctor sessions must not overlap."); }
        return await GetSessions(id, db);
    }

    private static async Task<IResult> GetLeaves(int id, ClaimsPrincipal user, MedoraDbContext db)
    {
        if (!await CanManageDoctor(id, user, db)) return ApiResults.Forbidden();
        var from = DateTimeOffset.UtcNow.AddDays(-30);
        return Results.Ok((await db.DoctorLeaves.AsNoTracking().Where(l => l.DoctorId == id && l.EndAt >= from).OrderBy(l => l.StartAt).ToListAsync())
            .Select(l => new LeaveDto(l.Id, ClinicTime.ToClinic(l.StartAt), ClinicTime.ToClinic(l.EndAt), l.Reason)));
    }

    private static async Task<IResult> AddLeave(int id, LeaveRequest req, ClaimsPrincipal user, MedoraDbContext db)
    {
        if (!await CanManageDoctor(id, user, db)) return ApiResults.Forbidden("You can only manage your own leave.");
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        if (req.EndAt <= req.StartAt) return ApiResults.Validation("endAt", "Leave must end after it starts.");
        var start = ClinicTime.ToClinic(req.StartAt); var end = ClinicTime.ToClinic(req.EndAt);
        var clashes = await db.Appointments.CountAsync(a => a.DoctorId == id && a.Status == AppointmentStatus.Confirmed && a.StartAt < end && a.EndAt > start);
        if (clashes > 0) return ApiResults.Conflict($"There are {clashes} confirmed appointment(s) during this period. Reschedule or cancel them first.");
        db.DoctorLeaves.Add(new DoctorLeave { DoctorId = id, StartAt = start, EndAt = end, Reason = req.Reason?.Trim() });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 50002 })
        { return ApiResults.Conflict("This leave overlaps an existing leave period."); }
        return await GetLeaves(id, user, db);
    }

    private static async Task<IResult> DeleteLeave(int id, int leaveId, ClaimsPrincipal user, MedoraDbContext db)
    {
        if (!await CanManageDoctor(id, user, db)) return ApiResults.Forbidden();
        var leave = await db.DoctorLeaves.FirstOrDefaultAsync(l => l.Id == leaveId && l.DoctorId == id);
        if (leave is null) return ApiResults.NotFound("Leave not found.");
        db.DoctorLeaves.Remove(leave);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    /// <summary>
    /// Admin creates a doctor account WITHOUT any password (none is accepted in the request, no temporary password is
    /// generated) and sends a single-use invitation link. The doctor sets their own password once when accepting it;
    /// until then the account has no password and an unconfirmed email, so it cannot sign in or request a reset.
    /// </summary>
    private static async Task<IResult> InviteDoctor(DoctorUpsertRequest req, UserManager<AppUser> users, MedoraDbContext db,
        IEmailSender email, IOptions<MedoraAuthOptions> opt)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        if (string.IsNullOrWhiteSpace(req.Email)) return ApiResults.Validation("email", "Email is required.");
        if (!await db.Specializations.AnyAsync(s => s.Id == req.SpecializationId)) return ApiResults.Validation("specializationId", "Unknown specialization.");
        var address = req.Email.Trim();
        // Duplicate protection: checked here for a friendly message, and enforced by Identity (RequireUniqueEmail) and
        // the unique user-name index.
        if (await users.FindByEmailAsync(address) is not null) return ApiResults.Conflict("An account with this email already exists.");

        await using var tx = await db.Database.BeginTransactionAsync();
        var user = new AppUser { UserName = address, Email = address, FirstName = req.FirstName.Trim(), LastName = req.LastName.Trim(), PhoneNumber = req.Phone };
        var created = await users.CreateAsync(user); // Identity's supported way to create an account with no password
        if (!created.Succeeded) return ApiResults.Identity(created);   // transaction not committed → rolled back
        var role = await users.AddToRoleAsync(user, Roles.Doctor);
        if (!role.Succeeded) return ApiResults.Identity(role);         // never leave a doctor account without its role
        var doctor = new Doctor { UserId = user.Id };
        Apply(doctor, req);
        db.Doctors.Add(doctor);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        await SendInvitationAsync(user, users, email, opt.Value);
        return Results.Created($"/api/doctors/{doctor.Id}", new
        {
            id = doctor.Id,
            message = $"Doctor account created. An invitation has been sent to {address} (simulated email). The doctor sets their own password when activating the account.",
        });
    }

    private static async Task<IResult> ResendInvitation(int id, UserManager<AppUser> users, MedoraDbContext db, IEmailSender email, IOptions<MedoraAuthOptions> opt)
    {
        var doc = await db.Doctors.Include(x => x.User).FirstOrDefaultAsync(x => x.Id == id);
        if (doc is null) return ApiResults.NotFound("Doctor not found.");
        if (await users.HasPasswordAsync(doc.User)) return ApiResults.Conflict("This doctor has already set a password.");
        // Phase 6: invitation tokens are bound to the security stamp, so rotating it first makes every earlier invitation
        // link invalid; only the newest link works. The account has no password yet, so no session is affected.
        var stamp = await users.UpdateSecurityStampAsync(doc.User);
        if (!stamp.Succeeded) return ApiResults.Identity(stamp);
        await SendInvitationAsync(doc.User, users, email, opt.Value);
        return Results.Ok(new { message = "Invitation sent again (simulated email). Earlier invitation links no longer work." });
    }

    private static async Task SendInvitationAsync(AppUser user, UserManager<AppUser> users, IEmailSender email, MedoraAuthOptions opt)
    {
        var token = await users.GenerateUserTokenAsync(user, TokenProviderNames.Invitation, TokenProviderNames.InvitationPurpose);
        var link = $"{opt.FrontendBaseUrl}/accept-invitation?userId={user.Id}&token={AuthEndpoints.EncodeToken(token)}";
        await email.SendAsync(new EmailMessage(user.Email!, "Your Medora doctor account invitation",
            $"Hello Dr. {user.LastName}, you have been invited to Medora. [invitation link sent — not stored in the log]",
            $"Hello Dr. {user.LastName},\n\nGanesa Meds has created your Medora account. Set your password here:\n{link}\n\nThis link expires in {opt.InvitationTokenHours:0} hours and can be used once."));
    }

    private static async Task<IResult> UpdateDoctor(int id, DoctorUpsertRequest req, ClaimsPrincipal user, MedoraDbContext db, UserManager<AppUser> users)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        if (!await CanManageDoctor(id, user, db)) return ApiResults.Forbidden("You can only edit your own profile.");
        var doc = await db.Doctors.Include(x => x.User).FirstOrDefaultAsync(x => x.Id == id);
        if (doc is null) return ApiResults.NotFound("Doctor not found.");
        if (!await db.Specializations.AnyAsync(s => s.Id == req.SpecializationId)) return ApiResults.Validation("specializationId", "Unknown specialization.");
        doc.User.FirstName = req.FirstName.Trim(); doc.User.LastName = req.LastName.Trim(); doc.User.PhoneNumber = req.Phone;
        // Doctors may edit their profile text; only Admin changes fee and specialization (clinic data).
        if (user.IsInRole(Roles.Admin)) Apply(doc, req);
        else { doc.Qualifications = req.Qualifications.Trim(); doc.YearsExperience = req.YearsExperience; doc.Bio = req.Bio?.Trim(); }
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static void Apply(Doctor d, DoctorUpsertRequest r)
    {
        d.SpecializationId = r.SpecializationId; d.Qualifications = r.Qualifications.Trim(); d.YearsExperience = r.YearsExperience;
        d.ConsultationFee = r.ConsultationFee; d.Room = r.Room?.Trim(); d.Bio = r.Bio?.Trim();
    }

    private static async Task<bool> CanManageDoctor(int doctorId, ClaimsPrincipal user, MedoraDbContext db) =>
        user.IsInRole(Roles.Admin) || (user.IsInRole(Roles.Doctor) && await db.Doctors.AnyAsync(x => x.Id == doctorId && x.UserId == user.UserId()));

    private static DoctorSummaryDto ToDto(Doctor d, DateTimeOffset? next, bool onDate, bool staff, bool pendingInvite) => new(
        d.Id, $"Dr. {d.User.FirstName} {d.User.LastName}", $"{Initial(d.User.FirstName)}{Initial(d.User.LastName)}", d.SpecializationId,
        d.Specialization.Name, d.Specialization.PractitionerTitle, d.Qualifications, d.YearsExperience, d.ConsultationFee, d.Room, d.Bio,
        d.IsActive && d.User.IsActive, next is { } n ? ClinicTime.ToClinic(n) : null, onDate, staff ? d.User.Email : null, pendingInvite, staff ? d.UserId : null);

    private static string Initial(string s) => string.IsNullOrEmpty(s) ? "" : s[..1].ToUpperInvariant();

    // ---------- patients ----------

    private static IQueryable<Patient> PatientsQ(MedoraDbContext db) => db.Patients.Include(p => p.User);

    private static async Task<IResult> MyPatientProfile(ClaimsPrincipal user, MedoraDbContext db)
    {
        var p = await PatientsQ(db).AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.UserId());
        return p is null ? ApiResults.NotFound("Patient profile not found.") : Results.Ok(ToDto(p, includeNic: true));
    }

    private static async Task<IResult> UpdateMyPatientProfile(PatientUpsertRequest req, ClaimsPrincipal user, MedoraDbContext db)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var p = await PatientsQ(db).FirstOrDefaultAsync(x => x.UserId == user.UserId());
        if (p is null) return ApiResults.NotFound("Patient profile not found.");
        Apply(p, req);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(p, includeNic: true));
    }

    private static async Task<IResult> SearchPatients(ClaimsPrincipal user, MedoraDbContext db, string? q)
    {
        var query = PatientsQ(db).AsNoTracking();
        if (user.IsInRole(Roles.Doctor))
        {
            var uid = user.UserId(); // doctors only see their own patients
            query = query.Where(p => db.Appointments.Any(a => a.PatientId == p.Id && a.Doctor.UserId == uid));
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            query = query.Where(p => (p.User.FirstName + " " + p.User.LastName).Contains(t) || p.User.Email!.Contains(t) || (p.User.PhoneNumber ?? "").Contains(t));
        }
        var list = await query.OrderBy(p => p.User.FirstName).ThenBy(p => p.User.LastName).Take(200).ToListAsync();
        return Results.Ok(list.Select(p => ToDto(p, includeNic: user.IsInRole(Roles.Admin))));
    }

    private static async Task<IResult> GetPatient(int id, ClaimsPrincipal user, MedoraDbContext db)
    {
        var p = await PatientsQ(db).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return ApiResults.NotFound("Patient not found.");
        if (user.IsInRole(Roles.Doctor) && !await db.Appointments.AnyAsync(a => a.PatientId == id && a.Doctor.UserId == user.UserId()))
            return ApiResults.Forbidden("You can only view your own patients.");
        return Results.Ok(ToDto(p, includeNic: user.IsInRole(Roles.Admin)));
    }

    /// <summary>Admin registers a walk-in patient (no password). The patient can later activate online via "Forgot password".</summary>
    private static async Task<IResult> CreatePatient(PatientUpsertRequest req, UserManager<AppUser> users, MedoraDbContext db)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        if (string.IsNullOrWhiteSpace(req.Email)) return ApiResults.Validation("email", "Email is required.");
        if (await users.FindByEmailAsync(req.Email.Trim()) is not null) return ApiResults.Conflict("An account with this email already exists.");
        await using var tx = await db.Database.BeginTransactionAsync();
        // Email is treated as confirmed because the clinic desk (Admin) verified the patient in person; this lets the patient use
        // "Forgot password" to set a password and sign in later.
        var user = new AppUser { UserName = req.Email.Trim(), Email = req.Email.Trim(), FirstName = req.FirstName.Trim(), LastName = req.LastName.Trim(), EmailConfirmed = true };
        var created = await users.CreateAsync(user);
        if (!created.Succeeded) return ApiResults.Identity(created);
        var role = await users.AddToRoleAsync(user, Roles.Patient);
        if (!role.Succeeded) return ApiResults.Identity(role); // never keep an account without its role (transaction rolled back)
        var p = new Patient { UserId = user.Id, User = user };
        Apply(p, req);
        db.Patients.Add(p);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Results.Created($"/api/patients/{p.Id}", ToDto(p, includeNic: true));
    }

    private static async Task<IResult> UpdatePatient(int id, PatientUpsertRequest req, MedoraDbContext db)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var p = await PatientsQ(db).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return ApiResults.NotFound("Patient not found.");
        Apply(p, req);
        await db.SaveChangesAsync();
        return Results.Ok(ToDto(p, includeNic: true));
    }

    private static void Apply(Patient p, PatientUpsertRequest r)
    {
        p.User.FirstName = r.FirstName.Trim(); p.User.LastName = r.LastName.Trim();
        p.User.PhoneNumber = string.IsNullOrWhiteSpace(r.Phone) ? null : r.Phone.Trim();
        p.DateOfBirth = r.DateOfBirth; p.Gender = r.Gender; p.Address = r.Address?.Trim(); p.EmergencyContact = r.EmergencyContact?.Trim();
        p.Nic = string.IsNullOrWhiteSpace(r.Nic) ? null : r.Nic.Trim().ToUpperInvariant();
    }

    private static PatientDto ToDto(Patient p, bool includeNic) => new(p.Id, p.UserId, p.User.FirstName, p.User.LastName, p.User.Email!,
        p.User.PhoneNumber, p.DateOfBirth, p.Gender, p.Address, p.EmergencyContact, includeNic ? p.Nic : null, p.User.IsActive, p.User.EmailConfirmed);

    // ---------- user activation (Admin manages patient & doctor accounts only) ----------

    private static async Task<IResult> SetActive(Guid userId, bool active, ClaimsPrincipal me, UserManager<AppUser> users)
    {
        if (userId == me.UserId()) return ApiResults.BadRequest("You cannot change your own account status.");
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null) return ApiResults.NotFound("User not found.");
        if (await users.IsInRoleAsync(user, Roles.Admin)) return ApiResults.Forbidden("Admin accounts are managed outside the application.");
        user.IsActive = active;
        await users.UpdateAsync(user);
        if (!active) await users.UpdateSecurityStampAsync(user); // existing sessions are rejected on their next request
        return Results.Ok(new { userId, isActive = active });
    }
}
