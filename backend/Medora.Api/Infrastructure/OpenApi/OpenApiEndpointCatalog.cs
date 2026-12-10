using Medora.Api.Features.Appointments;
using Medora.Api.Features.Auth;
using Medora.Api.Features.Directory;
using Medora.Api.Features.Health;
using Medora.Api.Features.Operations;
using Medora.Api.Features.Scheduling;
using Microsoft.AspNetCore.Mvc;

namespace Medora.Api.Infrastructure.OpenApi;

/// <summary>One documented response of an endpoint. <c>Type</c> null = no body.</summary>
public sealed record ApiResponseDoc(int Status, string Description, Type? Type = null, string ContentType = "application/json");

/// <summary>OpenAPI documentation of one endpoint (metadata only; it never changes runtime behaviour).</summary>
public sealed record ApiEndpointDoc(string Module, string Summary, string Description, params ApiResponseDoc[] Responses)
{
    /// <summary>Resource-ownership and business rules, shown in the operation description.</summary>
    public string? Rules { get; init; }
    /// <summary>A valid fictional JSON request body example.</summary>
    public string? RequestExample { get; init; }
    /// <summary>Descriptions for path/query parameters, by parameter name.</summary>
    public IReadOnlyDictionary<string, string>? Parameters { get; init; }
}

/// <summary>
/// Summary, description, module tag and responses for every application endpoint, keyed by "METHOD /route" (route
/// constraints removed, as in the OpenAPI document). Applied by <see cref="MedoraOpenApi"/>. An endpoint that is missing
/// here is shown as "UNDOCUMENTED" and fails the OpenAPI coverage test.
/// </summary>
public static class OpenApiEndpointCatalog
{
    // ---------- module tags (order = order in Swagger UI) ----------
    public const string Auth = "Authentication and Authorization";
    public const string Profile = "User Profile Management";
    public const string Accounts = "User Account Management";
    public const string Clinic = "Clinic Features and Public APIs";
    public const string Patients = "Patient Management";
    public const string Doctors = "Doctor Management";
    public const string Invitations = "Doctor Invitation and Activation";
    public const string Schedule = "Doctor Schedule and Availability";
    public const string Leave = "Doctor Leave Management";
    public const string Appointments = "Appointment Management";
    public const string CheckIn = "Patient Check-in";
    public const string Payments = "Payment Management";
    public const string Records = "Medical Records Management";
    public const string Online = "Online Video Consultation";
    public const string Links = "Meeting Link Management";
    public const string Notifications = "Notification Management";
    public const string Messages = "Simulated Email and SMS";
    public const string Reports = "Dashboard and Reporting";
    public const string Csv = "CSV Export";
    public const string Health = "System Health";

    public static readonly (string Name, string Description)[] Modules =
    [
        (Auth, "Antiforgery token, patient self-registration, email verification, sign-in/out, password reset and change. Cookie authentication (ASP.NET Core Identity), not JWT."),
        (Profile, "The signed-in patient's or doctor's own profile."),
        (Accounts, "Admin activates or deactivates patient and doctor accounts. Deactivation ends existing sessions immediately."),
        (Clinic, "Public, read-only clinic feature switches used before sign-in."),
        (Patients, "Patient search and details for staff; walk-in patient registration and updates by Admin."),
        (Doctors, "Specializations, doctor search and doctor profiles."),
        (Invitations, "Admin creates a doctor account without a password and sends a single-use invitation; the doctor activates it and sets their own password."),
        (Schedule, "Weekly doctor sessions and the bookable time slots computed from them."),
        (Leave, "Doctor leave periods (they block slots; overlaps are rejected)."),
        (Appointments, "In-person and online booking, listing, cancellation, rescheduling, no-show, completion and reminders. Double booking is prevented by serializable transactions and unique time-block indexes."),
        (CheckIn, "Admin checks in a patient who has arrived for an in-person appointment (online consultations need no check-in)."),
        (Payments, "SIMULATED payments only (no real gateway, no card data). Payment is separate from confirmation: a booked appointment is already Confirmed."),
        (Records, "Consultation notes. Patients see the clinical summary only; private notes go only to the doctor who wrote them; Admin has no access."),
        (Online, "Joining an online consultation through an external Zoom meeting link. Medora does not host, embed or record video."),
        (Links, "Adding, reading and removing the external Zoom meeting link of an online consultation."),
        (Notifications, "In-app notifications (the Angular app polls these; SignalR is not implemented)."),
        (Messages, "Log of SIMULATED email and SMS messages (no real delivery)."),
        (Reports, "Role-specific dashboards and the database-driven report summary."),
        (Csv, "Appointment report as a CSV file."),
        (Health, "Service and database health for local checks."),
    ];

    // ---------- shorthand ----------
    private static ApiResponseDoc Ok<T>(string d = "Success.") => new(200, d, typeof(T));
    private static ApiResponseDoc Ok(string d, Type t) => new(200, d, t);
    private static ApiResponseDoc NoContent(string d = "Success. No response body.") => new(204, d);
    private static ApiResponseDoc Validation(string d = "Validation failed (`errors` lists the messages per field).") => new(400, d, typeof(HttpValidationProblemDetails), "application/problem+json");
    private static ApiResponseDoc Problem(int status, string d) => new(status, d, typeof(ProblemDetails), "application/problem+json");
    private static ApiResponseDoc Problem400(string d) => Problem(400, d);
    private static ApiResponseDoc NotFound(string d) => Problem(404, d);
    private static ApiResponseDoc Conflict(string d) => Problem(409, d);
    private static ApiResponseDoc Forbidden(string d) => Problem(403, d);

    private static readonly Dictionary<string, string> IdParam = new() { ["id"] = "Appointment ID (integer)." };
    private static readonly Dictionary<string, string> DoctorIdParam = new() { ["id"] = "Doctor ID (integer, the doctor profile ID, not the user ID)." };
    private static readonly Dictionary<string, string> PatientIdParam = new() { ["id"] = "Patient ID (integer, the patient profile ID, not the user ID)." };
    private static readonly Dictionary<string, string> RangeParams = new()
    {
        ["from"] = "First day (yyyy-MM-dd, clinic time). Default: today − 30 days.",
        ["to"] = "Last day, inclusive (yyyy-MM-dd, clinic time). Default: today + 30 days.",
    };

    private const string NoBodyNote = "This endpoint has no request body; send an empty POST.";

    public static readonly IReadOnlyDictionary<string, ApiEndpointDoc> Entries = new Dictionary<string, ApiEndpointDoc>(StringComparer.OrdinalIgnoreCase)
    {
        // ======================= System health / clinic =======================
        ["GET /api/health"] = new(Health, "Get service and database health",
            "Checks the SQL Server connection, compatibility level and pending EF Core migrations. Exposes no personal data.",
            Ok<HealthResponse>("`Healthy` (no pending migrations) or `Degraded` (pending migrations)."),
            new ApiResponseDoc(503, "`Unhealthy`: the database cannot be reached.", typeof(HealthResponse))),
        ["GET /api/clinic/features"] = new(Clinic, "Get public clinic feature switches",
            "Tells the landing and booking pages whether online consultation is enabled and how the join window is configured. The booking endpoint still enforces the switch on the server.",
            Ok<ClinicFeatures>()),

        // ======================= Authentication =======================
        ["GET /api/auth/antiforgery"] = new(Auth, "Issue the antiforgery (XSRF) token",
            "Sets the `Medora.Antiforgery` cookie (HttpOnly) and the readable `XSRF-TOKEN` cookie. Send the `XSRF-TOKEN` value in the `X-XSRF-TOKEN` header of every POST, PUT, PATCH or DELETE request. Call this first in a new browser session. Login and logout issue a fresh token automatically.",
            NoContent("Cookies set. No response body.")),
        ["POST /api/auth/register"] = new(Auth, "Register a new patient account",
            "Creates a Patient account (the role is always assigned by the server; the request has no role field) and sends a SIMULATED verification email. Returns the same generic 202 response whether or not the email is already registered, to prevent account enumeration.",
            new ApiResponseDoc(202, "Accepted (generic message).", typeof(MessageResponse)), Validation("Validation failed, or the password breaks the password policy (`errors.password`)."))
        {
            Rules = "Password policy: at least 8 characters with an uppercase letter, a lowercase letter and a digit. The account cannot sign in until the email is verified. Rate-limited per client IP.",
            RequestExample = """{ "firstName": "Nimal", "lastName": "Perera", "email": "nimal.perera@example.com", "phone": "0771234567", "password": "Example-Pass-123" }""",
        },
        ["POST /api/auth/confirm-email"] = new(Auth, "Verify an email address",
            "Confirms the email address with the `userId` and `token` from the verification link.",
            Ok<MessageResponse>("Verified, or already verified."), Validation(), Problem400("The link is invalid or has expired."))
        {
            RequestExample = """{ "userId": "3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55", "token": "Q2ZESjhGRXhhbXBsZVRva2Vu" }""",
            Rules = "Rate-limited per client IP.",
        },
        ["POST /api/auth/resend-verification"] = new(Auth, "Resend the verification email",
            "Sends a new SIMULATED verification email if the account exists and is not yet verified. Always returns the same generic 202 response.",
            new ApiResponseDoc(202, "Accepted (generic message).", typeof(MessageResponse)), Validation())
        {
            RequestExample = """{ "email": "nimal.perera@example.com" }""",
            Rules = "Repeated requests within the cool-down period (default 60 s) are silently ignored. Rate-limited per client IP.",
        },
        ["POST /api/auth/login"] = new(Auth, "Sign in",
            "Checks the email and password and, on success, sets the HttpOnly `Medora.Auth` cookie and a fresh `XSRF-TOKEN` cookie bound to the new session. Returns the signed-in user and their role.",
            Ok<MeResponse>("Signed in."), Validation(),
            Problem(401, "Invalid email or password."),
            Problem(403, "Email not verified (`code`: `email_not_confirmed`) or account deactivated (`code`: `account_deactivated`)."),
            Problem(423, "Locked for 15 minutes after 5 failed attempts."))
        {
            RequestExample = """{ "email": "nimal.perera@example.com", "password": "Example-Pass-123", "rememberMe": false }""",
            Rules = "`rememberMe: true` makes the cookie persistent (8-hour sliding expiry either way). Rate-limited per client IP. An antiforgery token from GET /api/auth/antiforgery is required even though the endpoint is anonymous.",
        },
        ["POST /api/auth/logout"] = new(Auth, "Sign out",
            "Clears the authentication cookie and issues a new anonymous `XSRF-TOKEN`.",
            NoContent()) { Rules = NoBodyNote },
        ["GET /api/auth/me"] = new(Auth, "Get the signed-in user",
            "Returns the user of the current session. The Angular app uses it to restore the session after a page reload.",
            Ok<MeResponse>()),
        ["POST /api/auth/forgot-password"] = new(Auth, "Request a password reset email",
            "Sends a SIMULATED reset email (link valid for 1 hour by default) when the account exists, is verified and active. Always returns the same generic 202 response.",
            new ApiResponseDoc(202, "Accepted (generic message).", typeof(MessageResponse)), Validation())
        {
            RequestExample = """{ "email": "nimal.perera@example.com" }""",
            Rules = "Walk-in patients created by Admin use this to set their first password. Rate-limited per client IP.",
        },
        ["POST /api/auth/reset-password"] = new(Auth, "Reset the password with a reset token",
            "Sets a new password using the token from the reset link. The token becomes unusable and all existing sessions of the user are signed out; any lockout is cleared.",
            Ok<MessageResponse>(), Validation("Validation failed or the new password breaks the policy."), Problem400("The link is invalid or has expired."))
        {
            RequestExample = """{ "email": "nimal.perera@example.com", "token": "Q2ZESjhGRXhhbXBsZVRva2Vu", "newPassword": "Example-Pass-456" }""",
            Rules = "Rate-limited per client IP.",
        },
        ["POST /api/auth/change-password"] = new(Auth, "Change the signed-in user's password",
            "Changes the password after checking the current one, then refreshes the session cookie.",
            Ok<MessageResponse>(), Validation("Validation failed, the current password is wrong or the new password breaks the policy (`errors.password`)."))
        {
            RequestExample = """{ "currentPassword": "Example-Pass-123", "newPassword": "Example-Pass-456" }""",
        },

        // ======================= Doctor invitation =======================
        ["POST /api/auth/accept-invitation"] = new(Invitations, "Activate an invited doctor account",
            "Verifies the single-use invitation token, confirms the doctor's email and sets the doctor's own password in one save. The doctor can then sign in.",
            Ok<MessageResponse>(), Validation("Validation failed or the password breaks the policy."), Problem400("The invitation link is invalid, expired or already used."))
        {
            RequestExample = """{ "userId": "7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f", "token": "SW52aXRhdGlvbkV4YW1wbGU", "password": "Example-Pass-123" }""",
            Rules = "Only for doctor accounts that have no password yet. Invitations expire (default 72 hours); a resend makes earlier links invalid. Rate-limited per client IP.",
        },
        ["POST /api/doctors/invitations"] = new(Invitations, "Create a doctor account and send an invitation",
            "Creates the doctor's user account (Doctor role) and profile WITHOUT a password, then sends a SIMULATED invitation email with a single-use activation link.",
            new ApiResponseDoc(201, "Created. `Location: /api/doctors/{id}`.", typeof(DoctorInvitationCreatedResponse)),
            Validation("Validation failed, `email` missing or unknown `specializationId`."), Conflict("An account with this email already exists."))
        {
            RequestExample = """{ "firstName": "Kamala", "lastName": "Silva", "email": "kamala.silva@example.com", "phone": "0712345678", "specializationId": 1, "qualifications": "MBBS (Colombo)", "yearsExperience": 8, "consultationFee": 2500.00, "room": "Room 3", "bio": "General practitioner (fictional)." }""",
            Rules = "The request has no password field: the Admin never sets a doctor's password. `email` is required here.",
        },
        ["POST /api/doctors/{id}/invitations/resend"] = new(Invitations, "Resend a doctor invitation",
            "Rotates the doctor's security stamp (all earlier invitation links stop working) and sends a new SIMULATED invitation email.",
            Ok<MessageResponse>(), NotFound("Doctor not found."), Conflict("The doctor has already set a password."))
        { Parameters = DoctorIdParam, Rules = NoBodyNote },

        // ======================= Profiles =======================
        ["GET /api/patients/me"] = new(Profile, "Get my patient profile",
            "Returns the signed-in patient's profile, including their NIC.",
            Ok<PatientDto>(), NotFound("Patient profile not found.")),
        ["PUT /api/patients/me"] = new(Profile, "Update my patient profile",
            "Updates the signed-in patient's name, phone, date of birth, gender, address, emergency contact and NIC. The email cannot be changed here (`email` is ignored).",
            Ok<PatientDto>(), Validation(), NotFound("Patient profile not found."))
        {
            RequestExample = """{ "firstName": "Nimal", "lastName": "Perera", "phone": "0771234567", "dateOfBirth": "1990-04-12", "gender": "Male", "address": "12 Example Road, Colombo 05", "emergencyContact": "Sunil Perera 0779876543", "nic": "000000000000" }""",
            Rules = "NIC must be 9 digits + V/X or 12 digits. The NIC is stored encrypted (ASP.NET Core Data Protection).",
        },
        ["GET /api/doctors/me"] = new(Profile, "Get my doctor profile",
            "Returns the signed-in doctor's profile (including `email` and `userId`).",
            Ok<DoctorSummaryDto>(), NotFound("Doctor profile not found.")),

        // ======================= Accounts =======================
        ["POST /api/users/{userId}/deactivate"] = new(Accounts, "Deactivate a user account",
            "Deactivates a patient or doctor account and rotates its security stamp, so existing sessions are rejected on their next request.",
            Ok<UserStatusResponse>(), Problem400("You cannot change your own account status."),
            Forbidden("Admin accounts are managed outside the application."), NotFound("User not found."))
        { Parameters = new Dictionary<string, string> { ["userId"] = "Identity user ID (GUID), e.g. `PatientDto.userId` or `DoctorSummaryDto.userId`." }, Rules = NoBodyNote },
        ["POST /api/users/{userId}/activate"] = new(Accounts, "Reactivate a user account",
            "Reactivates a patient or doctor account.",
            Ok<UserStatusResponse>(), Problem400("You cannot change your own account status."),
            Forbidden("Admin accounts are managed outside the application."), NotFound("User not found."))
        { Parameters = new Dictionary<string, string> { ["userId"] = "Identity user ID (GUID)." }, Rules = NoBodyNote },

        // ======================= Patients =======================
        ["GET /api/patients"] = new(Patients, "Search patients",
            "Lists up to 200 patients, optionally filtered by name, email or phone.",
            Ok("Matching patients.", typeof(PatientDto[])))
        {
            Parameters = new Dictionary<string, string> { ["q"] = "Optional text matched against full name, email or phone." },
            Rules = "Doctors only see patients who have (or had) an appointment with them. `nic` is returned to Admin only (`null` for doctors).",
        },
        ["GET /api/patients/{id}"] = new(Patients, "Get a patient",
            "Returns one patient's details.",
            Ok<PatientDto>(), Forbidden("A doctor requested a patient who is not their own."), NotFound("Patient not found."))
        { Parameters = PatientIdParam, Rules = "Doctors only for their own patients. `nic` is returned to Admin only." },
        ["POST /api/patients"] = new(Patients, "Register a walk-in patient",
            "Admin creates a patient account without a password (email treated as verified because the desk checked it in person). The patient can later set a password with forgot-password.",
            new ApiResponseDoc(201, "Created. `Location: /api/patients/{id}`.", typeof(PatientDto)),
            Validation("Validation failed or `email` missing."), Conflict("An account with this email already exists."))
        {
            RequestExample = """{ "firstName": "Sita", "lastName": "Fernando", "email": "sita.fernando@example.com", "phone": "0765554433", "dateOfBirth": "1985-09-02", "gender": "Female", "address": "4 Sample Lane, Kandy", "emergencyContact": "Ravi Fernando 0761112233", "nic": "000000000V" }""",
        },
        ["PUT /api/patients/{id}"] = new(Patients, "Update a patient",
            "Admin updates a patient's details (`email` is ignored).",
            Ok<PatientDto>(), Validation(), NotFound("Patient not found."))
        {
            Parameters = PatientIdParam,
            RequestExample = """{ "firstName": "Sita", "lastName": "Fernando", "phone": "0765554433", "dateOfBirth": "1985-09-02", "gender": "Female", "address": "4 Sample Lane, Kandy", "emergencyContact": "Ravi Fernando 0761112233", "nic": "000000000V" }""",
        },

        // ======================= Doctors =======================
        ["GET /api/specializations"] = new(Doctors, "List specializations",
            "Returns all medical specializations (used for the doctor search filter and doctor forms).",
            Ok("All specializations.", typeof(SpecializationDto[]))),
        ["GET /api/doctors"] = new(Doctors, "Search doctors",
            "Lists active doctors with their next available slot (searching 14 days ahead).",
            Ok("Matching doctors.", typeof(DoctorSummaryDto[])))
        {
            Parameters = new Dictionary<string, string>
            {
                ["q"] = "Optional text matched against doctor name, specialization or practitioner title.",
                ["specializationId"] = "Optional specialization filter.",
                ["date"] = "Optional date (yyyy-MM-dd): only doctors with at least one free slot that day are returned.",
                ["includeInactive"] = "Admin only: `true` also returns deactivated doctors.",
            },
            Rules = "`email`, `userId` and `invitationPending` are filled for Admin only.",
        },
        ["GET /api/doctors/{id}"] = new(Doctors, "Get a doctor",
            "Returns one doctor's profile and next available slot.",
            Ok<DoctorSummaryDto>(), NotFound("Doctor not found (or deactivated, for non-Admin callers)."))
        { Parameters = DoctorIdParam },
        ["PUT /api/doctors/{id}"] = new(Doctors, "Update a doctor profile",
            "Admin updates all profile fields. A doctor may update only their own name, phone, qualifications, years of experience and bio; fee, room and specialization changes by a doctor are ignored.",
            NoContent("Updated."), Validation("Validation failed or unknown `specializationId`."),
            Forbidden("A doctor tried to edit another doctor's profile."), NotFound("Doctor not found."))
        {
            Parameters = DoctorIdParam,
            RequestExample = """{ "firstName": "Kamala", "lastName": "Silva", "phone": "0712345678", "specializationId": 1, "qualifications": "MBBS (Colombo), MD", "yearsExperience": 9, "consultationFee": 2750.00, "room": "Room 3", "bio": "General practitioner (fictional)." }""",
        },

        // ======================= Schedule =======================
        ["GET /api/doctors/{id}/slots"] = new(Schedule, "Get a doctor's time slots for a day",
            "Computes the day's slots from the doctor's weekly sessions. A slot is `available: false` when it is in the past, during leave or overlaps an existing appointment.",
            Ok("Slots in clinic time (+05:30).", typeof(Slot[])), Problem400("`date` missing or not a valid yyyy-MM-dd date."), NotFound("Doctor not found or inactive."))
        {
            Parameters = new Dictionary<string, string> { ["id"] = "Doctor ID (integer).", ["date"] = "Required day (yyyy-MM-dd, clinic time)." },
        },
        ["GET /api/doctors/{id}/sessions"] = new(Schedule, "Get a doctor's weekly sessions",
            "Returns the current and future weekly sessions. `dayOfWeek`: 0 = Sunday … 6 = Saturday; times are HH:mm.",
            Ok("Sessions (an empty list if none, including for an unknown doctor ID).", typeof(SessionDto[])))
        { Parameters = DoctorIdParam },
        ["PUT /api/doctors/{id}/sessions"] = new(Schedule, "Replace a doctor's weekly sessions",
            "Replaces the weekly schedule from today. Past sessions are kept for history. Returns the new sessions.",
            Ok("The new sessions.", typeof(SessionDto[])),
            Validation("Invalid times, slot length not 15/30/45/60, times not on the quarter hour, or overlapping sessions on the same day."),
            Forbidden("A doctor tried to change another doctor's schedule."), Conflict("Doctor sessions must not overlap (database trigger)."))
        {
            Parameters = DoctorIdParam,
            RequestExample = """[ { "dayOfWeek": 1, "startTime": "09:00", "endTime": "12:00", "slotMinutes": 30 }, { "dayOfWeek": 3, "startTime": "14:00", "endTime": "17:00", "slotMinutes": 15 } ]""",
            Rules = "A doctor may manage only their own schedule; Admin may manage any doctor's schedule.",
        },

        // ======================= Leave =======================
        ["GET /api/doctors/{id}/leaves"] = new(Leave, "Get a doctor's leave periods",
            "Returns leave periods that ended in the last 30 days or later.",
            Ok("Leave periods.", typeof(LeaveDto[])), Forbidden("A doctor requested another doctor's leave."))
        { Parameters = DoctorIdParam, Rules = "Own leave for doctors; any doctor for Admin." },
        ["POST /api/doctors/{id}/leaves"] = new(Leave, "Add a leave period",
            "Adds a leave period and returns the updated list (status 200, not 201).",
            Ok("Updated leave list.", typeof(LeaveDto[])), Validation("`endAt` is not after `startAt`."),
            Forbidden("A doctor tried to add leave for another doctor."),
            Conflict("Confirmed appointments fall in this period, or it overlaps an existing leave."))
        {
            Parameters = DoctorIdParam,
            RequestExample = """{ "startAt": "2026-12-24T00:00:00+05:30", "endAt": "2026-12-26T23:59:00+05:30", "reason": "Annual leave" }""",
            Rules = "Rejected while confirmed appointments exist in the period (reschedule or cancel them first).",
        },
        ["DELETE /api/doctors/{id}/leaves/{leaveId}"] = new(Leave, "Delete a leave period",
            "Removes one leave period of the doctor.",
            NoContent("Deleted."), Forbidden("A doctor tried to delete another doctor's leave."), NotFound("Leave not found."))
        { Parameters = new Dictionary<string, string> { ["id"] = "Doctor ID (integer).", ["leaveId"] = "Leave ID (integer)." } },

        // ======================= Appointments =======================
        ["GET /api/appointments"] = new(Appointments, "List appointments",
            "Lists appointments visible to the caller (up to `take`, default 200, maximum 500). Upcoming and default lists are sorted by start time ascending; `scope=past` descending.",
            Ok("Appointments.", typeof(AppointmentDto[])))
        {
            Parameters = new Dictionary<string, string>
            {
                ["scope"] = "`upcoming` (Confirmed or CheckedIn, not yet ended) or `past` (ended, Completed, Cancelled or NoShow). Omit for all.",
                ["date"] = "Only appointments starting on this day (yyyy-MM-dd, clinic time).",
                ["from"] = "Only appointments starting on or after this day.",
                ["to"] = "Only appointments starting on or before this day.",
                ["doctorId"] = "Filter by doctor ID.",
                ["patientId"] = "Filter by patient ID.",
                ["status"] = "Filter by status: Confirmed, CheckedIn, Completed, Cancelled or NoShow (case-insensitive; unknown values are ignored).",
                ["q"] = "Text matched against reference, patient name or doctor name.",
                ["take"] = "Maximum rows (1–500, default 200).",
            },
            Rules = "Ownership: patients see only their own appointments, doctors only their own, Admin all.",
        },
        ["GET /api/appointments/{id}"] = new(Appointments, "Get an appointment",
            "Returns one appointment. The meeting link is never included (only `hasMeetingLink`).",
            Ok<AppointmentDto>(), NotFound("Not found or not visible to the caller."))
        { Parameters = IdParam, Rules = "Patients: own; doctors: own; Admin: all. Other users' appointments return 404." },
        ["POST /api/appointments"] = new(Appointments, "Book an appointment",
            "Books an in-person or online appointment. The appointment is created directly as `Confirmed`; payment is separate and optional before the visit. A Patient books for themself; an Admin books for a patient (`patientId`, booking channel `Reception`, used for walk-ins).",
            new ApiResponseDoc(201, "Created and confirmed. `Location: /api/appointments/{id}`.", typeof(AppointmentDto)),
            Validation("Validation failed, unknown/inactive doctor (`errors.doctorId`) or Admin without `patientId`."),
            Problem400("The patient account is deactivated."),
            Forbidden("The signed-in patient has no patient profile."),
            Conflict("Slot in the past, outside the doctor's sessions, already taken, the patient already has an appointment at that time, or online consultation disabled (`code`: `online_unavailable`)."))
        {
            RequestExample = """{ "doctorId": 1, "startAt": "2026-12-15T09:30:00+05:30", "reason": "Follow-up visit", "consultationType": "Online" }""",
            Rules = "`startAt` must exactly match a free slot from GET /api/doctors/{id}/slots. Double booking (overlapping intervals for the doctor or the patient) is blocked by a serializable transaction and unique time-block indexes. `consultationType`: `InPerson` (default) or `Online`. `patientId` is ignored for patients.",
        },
        ["POST /api/appointments/{id}/cancel"] = new(Appointments, "Cancel an appointment",
            "Cancels a confirmed appointment, frees the slot, deletes any meeting link and marks any successful (simulated) payment as Refunded.",
            Ok<AppointmentDto>("Cancelled."), Validation(), NotFound("Not found or not visible to the caller."),
            Conflict("Not Confirmed, or a patient is past the change cut-off (default 2 hours before the start)."))
        {
            Parameters = IdParam,
            RequestExample = """{ "reason": "Unable to attend" }""",
            Rules = "Patients: own appointments, only up to the cut-off. Admin: any confirmed appointment at any time.",
        },
        ["POST /api/appointments/{id}/reschedule"] = new(Appointments, "Reschedule an appointment",
            "Moves a confirmed appointment to another free slot of the same doctor. An online consultation keeps its meeting link (the doctor is reminded to update the Zoom meeting).",
            Ok<AppointmentDto>("Rescheduled."), NotFound("Not found or not visible to the caller."),
            Conflict("Not Confirmed, past the patient cut-off, or the new slot is not available."))
        {
            Parameters = IdParam,
            RequestExample = """{ "startAt": "2026-12-16T10:00:00+05:30" }""",
            Rules = "Patients: own appointments, only up to the cut-off. Admin: any confirmed appointment. Same double-booking protection as booking.",
        },
        ["POST /api/appointments/{id}/no-show"] = new(Appointments, "Mark an appointment as no-show",
            "Marks a confirmed appointment whose start time has passed as `NoShow` and deletes any meeting link.",
            Ok<AppointmentDto>(), NotFound("Not found or not visible to the caller."), Conflict("Not Confirmed, or the appointment has not started yet."))
        { Parameters = IdParam, Rules = "Doctors: own appointments only. Admin: all. " + NoBodyNote },
        ["POST /api/appointments/{id}/complete"] = new(Appointments, "Complete a consultation",
            "Marks a Confirmed or CheckedIn appointment as `Completed` and deletes any meeting link. Consultation notes must be saved first.",
            Ok<AppointmentDto>(), NotFound("Not found or not the doctor's own appointment."),
            Conflict("Wrong status, or no consultation notes saved yet."))
        { Parameters = IdParam, Rules = "Only the appointment's own doctor. " + NoBodyNote },
        ["POST /api/appointments/{id}/reminders"] = new(Appointments, "Send a reminder now",
            "Sends a reminder for a confirmed appointment: in-app notification, SIMULATED email and (if the patient has a phone number) SIMULATED SMS. Online reminders explain how to join but never contain the link.",
            Ok<MessageResponse>(), NotFound("Appointment not found."), Conflict("Not Confirmed."))
        { Parameters = IdParam, Rules = "Automatic reminders are also sent by a background service 24 h and 2 h before. " + NoBodyNote },

        // ======================= Check-in =======================
        ["POST /api/appointments/{id}/check-in"] = new(CheckIn, "Check in a patient",
            "Marks an in-person, confirmed appointment as `CheckedIn` on the appointment day and notifies the doctor.",
            Ok<AppointmentDto>(), NotFound("Appointment not found."),
            Conflict("Not Confirmed, an online consultation (no check-in needed), or not the appointment day."))
        { Parameters = IdParam, Rules = NoBodyNote },

        // ======================= Payments =======================
        ["POST /api/appointments/{id}/payments/simulated"] = new(Payments, "Make a SIMULATED card payment",
            "Records a SIMULATED card payment for the patient's own appointment (no card data is collected; `outcome` chooses the result). The amount is the doctor's consultation fee in LKR.",
            Ok<AppointmentDto>("Payment succeeded (`paymentStatus`: `Paid`)."),
            Validation("`outcome` must be `success` or `fail`."),
            Problem(402, "Simulated payment declined; no money taken (`transactionReference` in the body)."),
            NotFound("Not found or not the patient's own appointment."),
            Conflict("Already paid, or the appointment is Cancelled or NoShow."))
        {
            Parameters = IdParam,
            RequestExample = """{ "outcome": "success" }""",
            Rules = "Payment does not change the appointment status: appointments are confirmed at booking. Only one successful payment per appointment (unique index). Payments are refunded (simulated) when the appointment is cancelled.",
        },
        ["POST /api/appointments/{id}/payments/cash"] = new(Payments, "Record a cash payment",
            "Admin records a cash payment at reception for the consultation fee.",
            Ok<AppointmentDto>("Recorded (`paymentStatus`: `Paid`)."), NotFound("Appointment not found."),
            Conflict("Already paid, or the appointment is Cancelled or NoShow."))
        { Parameters = IdParam, Rules = NoBodyNote },

        // ======================= Medical records =======================
        ["GET /api/appointments/{id}/medical-record"] = new(Records, "Get the consultation notes of an appointment",
            "Returns the consultation record. Patients receive the clinical summary with `notes: null`; the appointment's doctor receives everything. Each read is audited.",
            Ok<MedicalRecordDto>(), NotFound("Appointment not visible to the caller, or no notes recorded yet."))
        { Parameters = IdParam, Rules = "Only the appointment's patient or doctor. Admin has no access (403). Private notes are never sent to patients." },
        ["PUT /api/appointments/{id}/medical-record"] = new(Records, "Save the consultation notes",
            "Creates or replaces the consultation record of the doctor's own appointment. Each write is audited.",
            Ok<MedicalRecordDto>(), Validation(), NotFound("Not found or not the doctor's own appointment."),
            Conflict("The appointment is Cancelled/NoShow, or it is not yet the appointment day."))
        {
            Parameters = IdParam,
            RequestExample = """{ "complaint": "Mild headache for three days", "diagnosis": "Tension-type headache", "treatment": "Rest and hydration", "prescription": "Paracetamol 500 mg as needed", "notes": "Private note for the treating doctor only (fictional).", "followUpDate": "2026-12-22" }""",
            Rules = "Only the appointment's own doctor. Complaint, diagnosis, treatment, prescription and notes are encrypted at rest (ASP.NET Core Data Protection).",
        },
        ["GET /api/patients/{patientId}/history"] = new(Records, "Get a patient's medical history",
            "Returns every consultation record of the patient, newest first. Private `notes` are returned only for visits recorded by the calling doctor (`null` for other doctors' visits). The access is audited.",
            Ok("Records.", typeof(MedicalRecordDto[])), Forbidden("The patient has never had an appointment with this doctor."))
        { Parameters = new Dictionary<string, string> { ["patientId"] = "Patient ID (integer)." }, Rules = "Doctors only, for their own patients (decision D21)." },

        // ======================= Online consultation =======================
        ["GET /api/appointments/{id}/meeting-link"] = new(Links, "Get meeting-link details",
            "Returns whether an online consultation has a link, its host and when it was updated. The `url` is returned ONLY to the assigned doctor (each such read is audited); Admin always gets `url: null`.",
            Ok<MeetingLinkInfo>(), NotFound("Not found or not the doctor's own appointment."), Conflict("In-person appointment."))
        { Parameters = IdParam },
        ["PUT /api/appointments/{id}/meeting-link"] = new(Links, "Add or replace the Zoom meeting link",
            "Stores (encrypted) a Zoom meeting link created outside Medora and notifies the patient that the link is ready (the notification never contains the link).",
            Ok<MeetingLinkInfo>("Saved. `url` is echoed only to the doctor."),
            Validation("`errors.url`: not HTTPS, not a Zoom host, wrong path or unsafe characters."),
            NotFound("Not found or not the doctor's own appointment."), Conflict("In-person appointment, or not Confirmed."))
        {
            Parameters = IdParam,
            RequestExample = """{ "url": "https://zoom.us/j/0000000000" }""",
            Rules = "Assigned doctor or Admin. Rules: absolute HTTPS URL, host zoom.us or a subdomain, default port, no user info or fragment, path /j/{9–11 digits}, /w/{9–11 digits} or /my/{name}, max 500 characters. Medora does not generate links and does not call the Zoom API.",
        },
        ["DELETE /api/appointments/{id}/meeting-link"] = new(Links, "Remove the meeting link",
            "Deletes the stored link (if any). Links are also deleted automatically on cancellation, completion and no-show.",
            NoContent("Removed (or there was none)."), NotFound("Not found or not the doctor's own appointment."), Conflict("In-person appointment."))
        { Parameters = IdParam, Rules = "Assigned doctor or Admin." },
        ["POST /api/appointments/{id}/join"] = new(Online, "Join an online consultation",
            "Returns the external Zoom link to the appointment's patient or doctor while the join window is open (15 minutes before the start until 30 minutes after the scheduled end, by default). The join is audited. Opening the link is not proof of attendance.",
            Ok<JoinInfo>("The link and window. Joining is allowed while payment is pending (`paymentStatus`)."),
            NotFound("Not found or not the caller's appointment."),
            Conflict("In-person, not Confirmed, too early (`code`: `join_not_open`), too late (`join_closed`) or no link yet (`no_link`); `opensAt`/`closesAt` are included for the window cases."))
        { Parameters = IdParam, Rules = "Patient (own) or assigned doctor only; Admin cannot join. " + NoBodyNote },

        // ======================= Notifications =======================
        ["GET /api/notifications"] = new(Notifications, "List my notifications",
            "Returns the caller's latest 100 notifications, newest first.",
            Ok("Notifications.", typeof(NotificationDto[])))
        { Parameters = new Dictionary<string, string> { ["unreadOnly"] = "`true` returns unread notifications only." }, Rules = "Own notifications only." },
        ["GET /api/notifications/unread-count"] = new(Notifications, "Count my unread notifications",
            "Returns the number of unread notifications. The Angular shell polls this every 30 seconds.",
            Ok<UnreadCountResponse>()),
        ["POST /api/notifications/{id}/read"] = new(Notifications, "Mark a notification as read",
            "Marks one of the caller's notifications as read.",
            NoContent(), NotFound("Not found or not the caller's notification."))
        { Parameters = new Dictionary<string, string> { ["id"] = "Notification ID (64-bit integer)." }, Rules = NoBodyNote },
        ["POST /api/notifications/read-all"] = new(Notifications, "Mark all my notifications as read",
            "Marks all of the caller's unread notifications as read.",
            NoContent()) { Rules = NoBodyNote },

        // ======================= Simulated messages =======================
        ["GET /api/messages"] = new(Messages, "List simulated email and SMS messages",
            "Returns the latest 200 SIMULATED outbound messages. Bodies never contain verification, reset or invitation tokens, or meeting links.",
            Ok("Messages.", typeof(MessageDto[])))
        { Parameters = new Dictionary<string, string> { ["channel"] = "Optional: `Email` or `Sms` (case-insensitive)." } },

        // ======================= Dashboards and reports =======================
        ["GET /api/dashboard/patient"] = new(Reports, "Get the patient dashboard",
            "Counts and the next upcoming appointment of the signed-in patient.",
            Ok<PatientDashboardResponse>()),
        ["GET /api/dashboard/doctor"] = new(Reports, "Get the doctor dashboard",
            "Today's appointments and counts for the signed-in doctor, including online consultations without a link.",
            Ok<DoctorDashboardResponse>()),
        ["GET /api/dashboard/admin"] = new(Reports, "Get the Admin dashboard",
            "Clinic-wide counts for today, revenue from (simulated and cash) payments today, and today's appointments.",
            Ok<AdminDashboardResponse>()),
        ["GET /api/reports/summary"] = new(Reports, "Get the report summary",
            "Appointment statistics for a date range: by status, doctor, channel and consultation type, patient activity, and doctor schedules.",
            Ok<ReportSummaryResponse>())
        {
            Parameters = RangeParams,
            Rules = "Doctors only see their own appointments and schedules. `payments` is filled for Admin only (`null` for doctors).",
        },
        ["GET /api/reports/appointments.csv"] = new(Csv, "Export appointments as CSV",
            "Downloads `medora-appointments-yyyyMMdd.csv` (UTF-8 with BOM, CRLF). Columns: Reference, Date, Time, Doctor, Specialization, Patient, Status, Channel, ConsultationType, Payment, AmountLKR. Meeting links are never exported; cells are protected against spreadsheet formula injection.",
            new ApiResponseDoc(200, "CSV file.", typeof(string), "text/csv"))
        { Parameters = RangeParams, Rules = "Doctors only export their own appointments." },
    };
}
