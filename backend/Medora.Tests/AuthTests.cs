using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Medora.Api.Domain;
using Medora.Api.Features.Auth;
using Medora.Api.Infrastructure.Messaging;
using Medora.Api.Infrastructure.Security;
using Medora.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Medora.Tests;

[Collection(DatabaseCollection.Name)]
public partial class AuthTests(MedoraApiFactory factory)
{
    private DevMailbox Mailbox => factory.Services.GetRequiredService<DevMailbox>();

    private (string userId, string token) LinkFrom(string email, string path)
    {
        var body = Mailbox.Latest(10, email).First(m => m.Body.Contains(path)).Body;
        var m = Regex.Match(body, $@"{Regex.Escape(path)}\?(?:userId|email)=([^&\s]+)&token=([A-Za-z0-9_\-]+)");
        Assert.True(m.Success, "No link found in the simulated email.");
        return (Uri.UnescapeDataString(m.Groups[1].Value), m.Groups[2].Value);
    }

    private static async Task<string?> Code(HttpResponseMessage r)
    {
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("code", out var c) ? c.GetString() : null;
    }

    [Fact]
    public async Task Patient_registers_verifies_email_through_simulated_mail_and_signs_in()
    {
        await using var data = new TestData(factory);
        var email = TestData.NewEmail("reg"); data.TrackEmail(email);
        var client = await factory.CreateApiClientAsync();

        var reg = await client.PostAsJsonAsync("/api/auth/register", new { firstName = "Kamal", lastName = "Test", email, password = TestData.Password });
        Assert.Equal(HttpStatusCode.Accepted, reg.StatusCode);

        // Not verified yet → normal login is refused with a specific code (only when the password is right).
        var early = await client.LoginAsync(email, TestData.Password);
        Assert.Equal(HttpStatusCode.Forbidden, early.StatusCode);
        Assert.Equal("email_not_confirmed", await Code(early));

        var (userId, token) = LinkFrom(email, "/verify-email");
        var confirm = await client.PostAsJsonAsync("/api/auth/confirm-email", new { userId, token });
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var login = await client.LoginAsync(email, TestData.Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Equal("Patient", me.GetProperty("role").GetString());
    }

    [Fact]
    public async Task Registration_ignores_any_role_sent_by_the_client()
    {
        await using var data = new TestData(factory);
        var email = TestData.NewEmail("escalate"); data.TrackEmail(email);
        var client = await factory.CreateApiClientAsync();
        await client.PostAsJsonAsync("/api/auth/register", new { firstName = "Eve", lastName = "Test", email, password = TestData.Password, role = "Receptionist", roles = new[] { "Receptionist", "Admin" } });

        await using var db = factory.CreateDbContext();
        var roles = await db.UserRoles.Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
            .Join(db.Users, x => x.UserId, u => u.Id, (x, u) => new { u.Email, x.Name }).Where(x => x.Email == email).Select(x => x.Name).ToListAsync();
        Assert.Equal([Roles.Patient], roles);
        // Exactly three roles exist (decision D15: Admin is the renamed Receptionist role, not an extra one).
        Assert.Equal(["ADMIN", "DOCTOR", "PATIENT"], await db.Roles.OrderBy(r => r.NormalizedName).Select(r => r.NormalizedName!).ToListAsync());
    }

    [Fact]
    public async Task Receptionist_role_is_renamed_to_Admin_in_place_and_admins_sign_in_as_Admin()
    {
        await using var data = new TestData(factory);
        await using (var db = factory.CreateDbContext())
        {
            // Same fixed role ID as before the rename, so existing user-role links are preserved by the migration.
            var role = await db.Roles.SingleAsync(r => r.Id == new Guid("7a1f0d3e-0000-4000-8000-000000000003"));
            Assert.Equal("Admin", role.Name);
            Assert.False(await db.Roles.AnyAsync(r => r.NormalizedName == "RECEPTIONIST"));
        }

        var (admin, _) = await data.CreateAccountAsync(Roles.Admin);
        var client = await factory.CreateApiClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync(admin.Email!, TestData.Password)).StatusCode); // fresh sign-in
        Assert.Equal("Admin", (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("role").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/dashboard/admin")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/messages")).StatusCode);

        // Patients and doctors still cannot use Admin endpoints.
        foreach (var other in new[] { Roles.Patient, Roles.Doctor })
        {
            var (u, _) = await data.CreateAccountAsync(other);
            var c = await factory.CreateApiClientAsync();
            await c.LoginAsync(u.Email!, TestData.Password);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/dashboard/admin")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/messages")).StatusCode);
        }
    }

    [Fact]
    public async Task Existing_sessions_take_their_role_from_the_database_on_the_next_request()
    {
        // This is what keeps sessions working after the rename migration: the security stamp is validated on every
        // request and the principal is rebuilt from the database, so the role claim follows the database row.
        await using var data = new TestData(factory);
        var (user, _) = await data.CreateAccountAsync(Roles.Patient);
        var client = await factory.CreateApiClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync(user.Email!, TestData.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/messages")).StatusCode);

        // Change only the user-role link (the security stamp is untouched), as the migration changes only the role row.
        await using (var db = factory.CreateDbContext())
        {
            var link = await db.UserRoles.SingleAsync(ur => ur.UserId == user.Id);
            db.UserRoles.Remove(link);
            var adminRoleId = await db.Roles.Where(r => r.NormalizedName == "ADMIN").Select(r => r.Id).SingleAsync();
            db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid> { UserId = user.Id, RoleId = adminRoleId });
            await db.SaveChangesAsync();
        }

        // Same cookie, no new sign-in: the session is still valid and now carries the Admin role.
        Assert.Equal("Admin", (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("role").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/messages")).StatusCode);
    }

    [Fact]
    public async Task Unsafe_requests_without_antiforgery_token_are_rejected_server_side()
    {
        var client = await factory.CreateApiClientAsync(primeAntiforgery: false);
        var r = await client.PostAsJsonAsync("/api/auth/login", new { email = "x@test.medora.invalid", password = "whatever" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("antiforgery", await Code(r));
    }

    [Fact]
    public async Task Account_locks_after_five_failed_attempts()
    {
        await using var data = new TestData(factory);
        var (user, _) = await data.CreateAccountAsync(Roles.Patient);
        var client = await factory.CreateApiClientAsync();
        for (var i = 0; i < 5; i++) await client.LoginAsync(user.Email!, "Wrong-Password-1");
        var r = await client.LoginAsync(user.Email!, TestData.Password); // even the right password is refused now
        Assert.Equal((HttpStatusCode)423, r.StatusCode);
    }

    [Fact]
    public async Task Forgot_and_reset_password_works_once_and_rejects_token_reuse()
    {
        await using var data = new TestData(factory);
        var (user, _) = await data.CreateAccountAsync(Roles.Patient);
        var client = await factory.CreateApiClientAsync();

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = user.Email })).StatusCode);
        // Unknown emails get the same response (no account enumeration).
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = "nobody@test.medora.invalid" })).StatusCode);

        var (emailParam, token) = LinkFrom(user.Email!, "/reset-password");
        Assert.Equal(user.Email, emailParam);
        const string newPassword = "New-Pass-5678";
        var reset = await client.PostAsJsonAsync("/api/auth/reset-password", new { email = user.Email, token, newPassword });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        var reuse = await client.PostAsJsonAsync("/api/auth/reset-password", new { email = user.Email, token, newPassword = "Another-Pass-9" });
        Assert.Equal(HttpStatusCode.BadRequest, reuse.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync(user.Email!, TestData.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync(user.Email!, newPassword)).StatusCode);
    }

    [Fact]
    public async Task Tampered_verification_token_is_rejected()
    {
        await using var data = new TestData(factory);
        var email = TestData.NewEmail("tamper"); data.TrackEmail(email);
        var client = await factory.CreateApiClientAsync();
        await client.PostAsJsonAsync("/api/auth/register", new { firstName = "T", lastName = "Test", email, password = TestData.Password });
        var (userId, token) = LinkFrom(email, "/verify-email");
        var r = await client.PostAsJsonAsync("/api/auth/confirm-email", new { userId, token = token[..^4] + "AAAA" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Verification_token_expires()
    {
        using var shortLived = factory.WithWebHostBuilder(b => b.UseSetting("Auth:EmailConfirmationTokenHours", "0.0003")); // ≈1 s
        await using var data = new TestData(factory);
        var email = TestData.NewEmail("expire"); data.TrackEmail(email);
        var client = await MedoraApiFactory.CreateApiClientAsync(shortLived);
        await client.PostAsJsonAsync("/api/auth/register", new { firstName = "Exp", lastName = "Test", email, password = TestData.Password });
        var body = shortLived.Services.GetRequiredService<DevMailbox>().Latest(5, email).First().Body;
        var m = Regex.Match(body, @"userId=([^&]+)&token=([A-Za-z0-9_\-]+)");
        await Task.Delay(TimeSpan.FromSeconds(2.5));
        var r = await client.PostAsJsonAsync("/api/auth/confirm-email", new { userId = m.Groups[1].Value, token = m.Groups[2].Value });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Resend_verification_is_throttled_per_account()
    {
        using var throttled = factory.WithWebHostBuilder(b => b.UseSetting("Auth:ResendCooldownSeconds", "60"));
        await using var data = new TestData(factory);
        var email = TestData.NewEmail("resend"); data.TrackEmail(email);
        var client = await MedoraApiFactory.CreateApiClientAsync(throttled);
        await client.PostAsJsonAsync("/api/auth/register", new { firstName = "R", lastName = "Test", email, password = TestData.Password });
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/auth/resend-verification", new { email })).StatusCode);
        await using var db = factory.CreateDbContext();
        Assert.Equal(1, await db.OutboundMessages.CountAsync(m => m.Recipient == email));
    }

    [Fact]
    public async Task Sensitive_auth_endpoints_are_rate_limited()
    {
        using var limited = factory.WithWebHostBuilder(b => b.UseSetting("Auth:AuthRequestsPerMinute", "3"));
        var client = await MedoraApiFactory.CreateApiClientAsync(limited);
        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++) codes.Add((await client.LoginAsync("ratelimit@test.medora.invalid", "x")).StatusCode);
        Assert.Contains(HttpStatusCode.TooManyRequests, codes);
    }

    [Fact]
    public async Task Message_log_never_contains_tokens()
    {
        await using var data = new TestData(factory);
        var email = TestData.NewEmail("log"); data.TrackEmail(email);
        var client = await factory.CreateApiClientAsync();
        await client.PostAsJsonAsync("/api/auth/register", new { firstName = "L", lastName = "Test", email, password = TestData.Password });
        await using var db = factory.CreateDbContext();
        var body = await db.OutboundMessages.Where(m => m.Recipient == email).Select(m => m.Body).SingleAsync();
        Assert.DoesNotContain("token=", body);
        Assert.Contains("token=", Mailbox.Latest(5, email).First().Body); // only the in-memory dev mailbox has the link
    }

    [Fact]
    public async Task Dev_mailbox_endpoint_does_not_exist_outside_development()
    {
        // Anonymous callers are stopped by the fallback "authenticated" policy (401) before routing can say 404;
        // a signed-in caller proves the route itself is not mapped outside Development.
        var anonymous = await factory.CreateApiClientAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/dev/mailbox")).StatusCode);
        await using var data = new TestData(factory);
        var (patient, _) = await data.CreateAccountAsync(Roles.Patient);
        var client = await factory.CreateApiClientAsync();
        await client.LoginAsync(patient.Email!, TestData.Password);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/dev/mailbox")).StatusCode);
    }

    [Fact]
    public async Task Doctor_invitation_sets_first_password_once()
    {
        await using var data = new TestData(factory);
        var (admin, _) = await data.CreateAccountAsync(Roles.Admin);
        var staff = await factory.CreateApiClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await staff.LoginAsync(admin.Email!, TestData.Password)).StatusCode);

        var email = TestData.NewEmail("invited"); data.TrackEmail(email);
        var invite = await staff.PostAsJsonAsync("/api/doctors/invitations", new
        {
            firstName = "Ruwan", lastName = "Test", email, specializationId = 2, qualifications = "MBBS", yearsExperience = 4, consultationFee = 3000
        });
        Assert.Equal(HttpStatusCode.Created, invite.StatusCode);

        var doctorClient = await factory.CreateApiClientAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await doctorClient.LoginAsync(email, "Doctor-Pass-123")).StatusCode); // no password yet

        var (userId, token) = LinkFrom(email, "/accept-invitation");
        Assert.Equal(HttpStatusCode.OK, (await doctorClient.PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token, password = "Doctor-Pass-123" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await doctorClient.PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token, password = "Other-Pass-456" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await doctorClient.LoginAsync(email, "Doctor-Pass-123")).StatusCode);
        var me = await doctorClient.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Equal("Doctor", me.GetProperty("role").GetString());
    }

    // ---- Phase 3: single-password doctor invitation workflow -------------------------------------------------

    private static object DoctorInvite(string email) => new
    {
        firstName = "Nadeesha", lastName = "Test", email, specializationId = 2, qualifications = "MBBS", yearsExperience = 4, consultationFee = 3000
    };

    private static async Task<HttpClient> SignedInAsync(WebApplicationFactory<Program> f, AppUser user)
    {
        var client = await MedoraApiFactory.CreateApiClientAsync(f);
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync(user.Email!, TestData.Password)).StatusCode);
        return client;
    }

    [Fact]
    public async Task Admin_creates_doctor_without_any_password_and_a_password_sent_by_the_client_is_ignored()
    {
        await using var data = new TestData(factory);
        var (admin, _) = await data.CreateAccountAsync(Roles.Admin);
        var staff = await SignedInAsync(factory, admin);

        var email = TestData.NewEmail("nopass"); data.TrackEmail(email);
        // A client that still sends a password (old form, crafted request) must not be able to set one.
        var invite = await staff.PostAsJsonAsync("/api/doctors/invitations", new
        {
            firstName = "Nadeesha", lastName = "Test", email, specializationId = 2, qualifications = "MBBS", yearsExperience = 4,
            consultationFee = 3000, password = "Admin-Chosen-123", confirmPassword = "Admin-Chosen-123"
        });
        Assert.Equal(HttpStatusCode.Created, invite.StatusCode);
        var body = await invite.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Contains("invitation has been sent", body.GetProperty("message").GetString());

        await using (var db = factory.CreateDbContext())
        {
            var user = await db.Users.SingleAsync(u => u.Email == email);
            Assert.Null(user.PasswordHash);          // no password exists until the doctor activates the account
            Assert.False(user.EmailConfirmed);
            Assert.True(user.IsActive);
            Assert.True(await db.Doctors.AnyAsync(d => d.UserId == user.Id));
        }

        var doctor = await factory.CreateApiClientAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await doctor.LoginAsync(email, "Admin-Chosen-123")).StatusCode);
        Assert.Contains(Mailbox.Latest(10, email), m => m.Body.Contains("/accept-invitation"));
    }

    [Fact]
    public async Task Duplicate_doctor_invitations_are_rejected_for_any_existing_account()
    {
        await using var data = new TestData(factory);
        var (admin, _) = await data.CreateAccountAsync(Roles.Admin);
        var (existingDoctor, _) = await data.CreateAccountAsync(Roles.Doctor);
        var (existingPatient, _) = await data.CreateAccountAsync(Roles.Patient);
        var staff = await SignedInAsync(factory, admin);

        var email = TestData.NewEmail("dup"); data.TrackEmail(email);
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/doctors/invitations", DoctorInvite(email))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync("/api/doctors/invitations", DoctorInvite(email))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync("/api/doctors/invitations", DoctorInvite(" " + email.ToUpperInvariant() + " "))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync("/api/doctors/invitations", DoctorInvite(existingDoctor.Email!))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsJsonAsync("/api/doctors/invitations", DoctorInvite(existingPatient.Email!))).StatusCode);

        await using var db = factory.CreateDbContext();
        Assert.Equal(1, await db.Users.CountAsync(u => u.NormalizedEmail == email.ToUpperInvariant()));
    }

    [Fact]
    public async Task Only_admins_can_create_doctor_accounts()
    {
        await using var data = new TestData(factory);
        var (patient, _) = await data.CreateAccountAsync(Roles.Patient);
        var (doctor, _) = await data.CreateAccountAsync(Roles.Doctor);
        var email = TestData.NewEmail("forbidden"); data.TrackEmail(email);

        var anonymous = await factory.CreateApiClientAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/doctors/invitations", DoctorInvite(email))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await SignedInAsync(factory, patient)).PostAsJsonAsync("/api/doctors/invitations", DoctorInvite(email))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await (await SignedInAsync(factory, doctor)).PostAsJsonAsync("/api/doctors/invitations", DoctorInvite(email))).StatusCode);

        await using var db = factory.CreateDbContext();
        Assert.False(await db.Users.AnyAsync(u => u.NormalizedEmail == email.ToUpperInvariant()));
    }

    [Fact]
    public async Task Tampered_invitation_token_is_rejected_and_the_account_stays_unactivated()
    {
        await using var data = new TestData(factory);
        var (admin, _) = await data.CreateAccountAsync(Roles.Admin);
        var staff = await SignedInAsync(factory, admin);
        var email = TestData.NewEmail("tamperinv"); data.TrackEmail(email);
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/doctors/invitations", DoctorInvite(email))).StatusCode);

        var (userId, token) = LinkFrom(email, "/accept-invitation");
        var client = await factory.CreateApiClientAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token = token[..^4] + "AAAA", password = "Doctor-Pass-123" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/accept-invitation", new { userId = Guid.NewGuid(), token, password = "Doctor-Pass-123" })).StatusCode);

        await using var db = factory.CreateDbContext();
        var user = await db.Users.SingleAsync(u => u.Email == email);
        Assert.Null(user.PasswordHash);
        Assert.False(user.EmailConfirmed);
    }

    [Fact]
    public async Task Expired_invitation_token_is_rejected()
    {
        // The configured minimum is 1 hour, so the test shortens only this test host's invitation lifetime.
        using var shortLived = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.PostConfigure<InvitationTokenOptions>(o => o.TokenLifespan = TimeSpan.FromSeconds(1))));
        await using var data = new TestData(factory);
        var (admin, _) = await data.CreateAccountAsync(Roles.Admin);
        var staff = await SignedInAsync(shortLived, admin);
        var email = TestData.NewEmail("expinv"); data.TrackEmail(email);
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/doctors/invitations", DoctorInvite(email))).StatusCode);

        var body = shortLived.Services.GetRequiredService<DevMailbox>().Latest(5, email).First(m => m.Body.Contains("/accept-invitation")).Body;
        var m = Regex.Match(body, @"userId=([^&]+)&token=([A-Za-z0-9_\-]+)");
        Assert.True(m.Success);
        await Task.Delay(TimeSpan.FromSeconds(2.5));

        var client = await MedoraApiFactory.CreateApiClientAsync(shortLived);
        var r = await client.PostAsJsonAsync("/api/auth/accept-invitation", new { userId = m.Groups[1].Value, token = m.Groups[2].Value, password = "Doctor-Pass-123" });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync(email, "Doctor-Pass-123")).StatusCode);
    }

    [Fact]
    public async Task Resent_invitation_activates_a_pending_doctor_and_is_refused_once_a_password_exists()
    {
        await using var data = new TestData(factory);
        var (admin, _) = await data.CreateAccountAsync(Roles.Admin);
        var staff = await SignedInAsync(factory, admin);
        var email = TestData.NewEmail("resendinv"); data.TrackEmail(email);
        var invite = await staff.PostAsJsonAsync("/api/doctors/invitations", DoctorInvite(email));
        var doctorId = (await invite.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var (_, firstToken) = LinkFrom(email, "/accept-invitation");

        Assert.Equal(HttpStatusCode.OK, (await staff.PostAsync($"/api/doctors/{doctorId}/invitations/resend", null)).StatusCode);
        var (userId, token) = LinkFrom(email, "/accept-invitation"); // the newest email
        Assert.NotEqual(firstToken, token);
        var client = await factory.CreateApiClientAsync();
        // Phase 6: resending cancels the earlier link; only the newest one activates the account.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token = firstToken, password = "Doctor-Pass-123" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token, password = "Doctor-Pass-123" })).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await staff.PostAsync($"/api/doctors/{doctorId}/invitations/resend", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync(email, "Doctor-Pass-123")).StatusCode);
    }

    [Fact]
    public async Task Existing_doctors_keep_signing_in_and_cannot_have_their_password_replaced_by_an_invitation()
    {
        await using var data = new TestData(factory);
        var (admin, _) = await data.CreateAccountAsync(Roles.Admin);
        var (doctor, doctorId) = await data.CreateAccountAsync(Roles.Doctor);

        var client = await SignedInAsync(factory, doctor);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Equal("Doctor", me.GetProperty("role").GetString());

        // Even a genuine invitation token cannot overwrite an existing password.
        string token;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var fresh = await users.FindByIdAsync(doctor.Id.ToString());
            token = AuthEndpoints.EncodeToken(await users.GenerateUserTokenAsync(fresh!, TokenProviderNames.Invitation, TokenProviderNames.InvitationPurpose));
        }
        var anonymous = await factory.CreateApiClientAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.PostAsJsonAsync("/api/auth/accept-invitation", new { userId = doctor.Id, token, password = "Hijack-Pass-999" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await (await SignedInAsync(factory, admin)).PostAsync($"/api/doctors/{doctorId}/invitations/resend", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await (await factory.CreateApiClientAsync()).LoginAsync(doctor.Email!, "Hijack-Pass-999")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await factory.CreateApiClientAsync()).LoginAsync(doctor.Email!, TestData.Password)).StatusCode);
    }

    [Fact]
    public async Task Invitation_tokens_only_work_for_doctor_accounts()
    {
        await using var data = new TestData(factory);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        // A password-less, non-doctor account: only the role check can stop an invitation token here.
        var email = TestData.NewEmail("notdoctor"); data.TrackEmail(email);
        var user = new AppUser { UserName = email, Email = email, FirstName = "Not", LastName = "Doctor" };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, Roles.Patient)).Succeeded);
        var token = AuthEndpoints.EncodeToken(await users.GenerateUserTokenAsync(user, TokenProviderNames.Invitation, TokenProviderNames.InvitationPurpose));

        var client = await factory.CreateApiClientAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/accept-invitation", new { userId = user.Id, token, password = "Patient-Pass-123" })).StatusCode);
        await using var db = factory.CreateDbContext();
        Assert.Null((await db.Users.SingleAsync(u => u.Id == user.Id)).PasswordHash);
    }

    [Fact]
    public async Task Activated_doctor_can_use_forgot_and_reset_password()
    {
        await using var data = new TestData(factory);
        var (admin, _) = await data.CreateAccountAsync(Roles.Admin);
        var staff = await SignedInAsync(factory, admin);
        var email = TestData.NewEmail("resetdoc"); data.TrackEmail(email);
        Assert.Equal(HttpStatusCode.Created, (await staff.PostAsJsonAsync("/api/doctors/invitations", DoctorInvite(email))).StatusCode);

        var client = await factory.CreateApiClientAsync();
        // Before activation the email is unconfirmed, so no reset email is sent (same 202 response, no enumeration).
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/auth/forgot-password", new { email })).StatusCode);
        Assert.DoesNotContain(Mailbox.Latest(10, email), m => m.Body.Contains("/reset-password"));

        var (userId, invitationToken) = LinkFrom(email, "/accept-invitation");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token = invitationToken, password = "Doctor-Pass-123" })).StatusCode);

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/auth/forgot-password", new { email })).StatusCode);
        var (_, resetToken) = LinkFrom(email, "/reset-password");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/reset-password", new { email, token = resetToken, newPassword = "Doctor-New-456" })).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.LoginAsync(email, "Doctor-Pass-123")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.LoginAsync(email, "Doctor-New-456")).StatusCode);
        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Equal("Doctor", me.GetProperty("role").GetString());
    }

    [Fact]
    public async Task Deactivated_user_loses_access_including_existing_session()
    {
        await using var data = new TestData(factory);
        var (patient, _) = await data.CreateAccountAsync(Roles.Patient);
        var (admin, _) = await data.CreateAccountAsync(Roles.Admin);
        var p = await factory.CreateApiClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await p.LoginAsync(patient.Email!, TestData.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await p.GetAsync("/api/auth/me")).StatusCode);

        var staff = await factory.CreateApiClientAsync();
        await staff.LoginAsync(admin.Email!, TestData.Password);
        Assert.Equal(HttpStatusCode.OK, (await staff.PostAsync($"/api/users/{patient.Id}/deactivate", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await p.GetAsync("/api/auth/me")).StatusCode);          // existing session revoked
        Assert.Equal(HttpStatusCode.Unauthorized, (await p.GetAsync("/api/appointments")).StatusCode);
        var again = await (await factory.CreateApiClientAsync()).LoginAsync(patient.Email!, TestData.Password);
        Assert.Equal(HttpStatusCode.Forbidden, again.StatusCode);                                          // and cannot sign in again
        Assert.Equal("account_deactivated", await Code(again));
    }

    [Fact]
    public async Task Deactivated_doctor_accounts_are_not_offered_to_patients_for_booking()
    {
        // Phase 7: search and booking already required an active user account; the profile and slot endpoints now agree.
        await using var data = new TestData(factory);
        var (admin, _) = await data.CreateAccountAsync(Roles.Admin);
        var (patient, _) = await data.CreateAccountAsync(Roles.Patient);
        var (doctor, doctorId) = await data.CreateAccountAsync(Roles.Doctor, withAllDaySessions: true);
        var staff = await SignedInAsync(factory, admin);
        var p = await SignedInAsync(factory, patient);
        var date = DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");
        Assert.Equal(HttpStatusCode.OK, (await p.GetAsync($"/api/doctors/{doctorId}/slots?date={date}")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await staff.PostAsync($"/api/users/{doctor.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await p.GetAsync($"/api/doctors/{doctorId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await p.GetAsync($"/api/doctors/{doctorId}/slots?date={date}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"/api/doctors/{doctorId}")).StatusCode); // the Admin still manages it
    }

    [Fact]
    public async Task Admin_cannot_deactivate_admins_and_patients_cannot_manage_users()
    {
        await using var data = new TestData(factory);
        var (r1, _) = await data.CreateAccountAsync(Roles.Admin);
        var (r2, _) = await data.CreateAccountAsync(Roles.Admin);
        var (patient, _) = await data.CreateAccountAsync(Roles.Patient);
        var staff = await factory.CreateApiClientAsync();
        await staff.LoginAsync(r1.Email!, TestData.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsync($"/api/users/{r2.Id}/deactivate", null)).StatusCode);

        var p = await factory.CreateApiClientAsync();
        await p.LoginAsync(patient.Email!, TestData.Password);
        Assert.Equal(HttpStatusCode.Forbidden, (await p.PostAsync($"/api/users/{r2.Id}/deactivate", null)).StatusCode);
    }

    [Fact]
    public async Task Auth_cookie_is_httponly_secure_and_samesite_strict()
    {
        await using var data = new TestData(factory);
        var (patient, _) = await data.CreateAccountAsync(Roles.Patient);
        var client = await factory.CreateApiClientAsync();
        var r = await client.LoginAsync(patient.Email!, TestData.Password);
        var cookie = r.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("Medora.Auth="));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expires", cookie, StringComparison.OrdinalIgnoreCase); // session cookie unless "remember me"

        var remembered = await (await factory.CreateApiClientAsync()).LoginAsync(patient.Email!, TestData.Password, remember: true);
        Assert.Contains("expires", remembered.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("Medora.Auth=")), StringComparison.OrdinalIgnoreCase);
    }
}
