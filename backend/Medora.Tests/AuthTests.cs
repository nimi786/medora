using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Medora.Api.Domain;
using Medora.Api.Infrastructure.Messaging;
using Medora.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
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
