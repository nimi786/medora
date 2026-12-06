using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text;
using Medora.Api.Data;
using Medora.Api.Domain;
using Medora.Api.Infrastructure;
using Medora.Api.Infrastructure.Messaging;
using Medora.Api.Infrastructure.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Medora.Api.Features.Auth;

public class RegisterRequest
{
    [Required, MaxLength(100)] public string FirstName { get; set; } = "";
    [Required, MaxLength(100)] public string LastName { get; set; } = "";
    [Required, EmailAddress, MaxLength(256)] public string Email { get; set; } = "";
    [Phone, MaxLength(20)] public string? Phone { get; set; }
    [Required, MaxLength(128)] public string Password { get; set; } = "";
}
public class LoginRequest
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required] public string Password { get; set; } = "";
    public bool RememberMe { get; set; }
}
public class EmailRequest { [Required, EmailAddress] public string Email { get; set; } = ""; }
public class ConfirmEmailRequest { [Required] public string UserId { get; set; } = ""; [Required] public string Token { get; set; } = ""; }
public class ResetPasswordRequest
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required] public string Token { get; set; } = "";
    [Required, MaxLength(128)] public string NewPassword { get; set; } = "";
}
public class ChangePasswordRequest
{
    [Required] public string CurrentPassword { get; set; } = "";
    [Required, MaxLength(128)] public string NewPassword { get; set; } = "";
}
public class AcceptInvitationRequest
{
    [Required] public string UserId { get; set; } = "";
    [Required] public string Token { get; set; } = "";
    [Required, MaxLength(128)] public string Password { get; set; } = "";
}

public record MeResponse(Guid Id, string Email, string FirstName, string LastName, string Role);

public static class AuthEndpoints
{
    public const string RateLimitPolicy = "auth";
    private const string GenericAccepted = "If the details are valid, we have sent an email with the next steps.";

    public static void MapAuthEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/auth").WithTags("Auth");

        // Issues the XSRF-TOKEN cookie that Angular echoes in the X-XSRF-TOKEN header (server-side validation: D3).
        g.MapGet("/antiforgery", (HttpContext ctx, IAntiforgery af) => { IssueXsrfCookie(ctx, af); return Results.NoContent(); })
            .AllowAnonymous();

        g.MapPost("/register", Register).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);
        g.MapPost("/confirm-email", ConfirmEmail).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);
        g.MapPost("/resend-verification", ResendVerification).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);
        g.MapPost("/login", Login).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);
        g.MapPost("/logout", Logout).AllowAnonymous();
        g.MapGet("/me", Me);
        g.MapPost("/forgot-password", ForgotPassword).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);
        g.MapPost("/reset-password", ResetPassword).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);
        g.MapPost("/change-password", ChangePassword);
        g.MapPost("/accept-invitation", AcceptInvitation).AllowAnonymous().RequireRateLimiting(RateLimitPolicy);
    }

    // ---------- Registration & email verification ----------

    private static async Task<IResult> Register(RegisterRequest req, UserManager<AppUser> users, MedoraDbContext db,
        IEmailSender email, IOptions<MedoraAuthOptions> opt)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var normalized = req.Email.Trim();
        var existing = await users.FindByEmailAsync(normalized);
        if (existing is not null)
        {
            // Same response whether or not the email exists (prevents account enumeration).
            if (!existing.EmailConfirmed && existing.IsActive && await users.IsInRoleAsync(existing, Roles.Patient))
                await SendVerificationAsync(existing, users, db, email, opt.Value, respectCooldown: true);
            return Results.Accepted(value: new { message = GenericAccepted });
        }

        var user = new AppUser
        {
            UserName = normalized, Email = normalized, FirstName = req.FirstName.Trim(), LastName = req.LastName.Trim(),
            PhoneNumber = string.IsNullOrWhiteSpace(req.Phone) ? null : req.Phone.Trim(),
        };
        await using var tx = await db.Database.BeginTransactionAsync();
        var created = await users.CreateAsync(user, req.Password);
        if (!created.Succeeded) return ApiResults.Identity(created);
        // The role is ALWAYS assigned by the server. The request has no role field at all.
        var role = await users.AddToRoleAsync(user, Roles.Patient);
        if (!role.Succeeded) return ApiResults.Identity(role); // never keep an account without its role (transaction rolled back)
        db.Patients.Add(new Patient { UserId = user.Id });
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        await SendVerificationAsync(user, users, db, email, opt.Value, respectCooldown: false);
        return Results.Accepted(value: new { message = GenericAccepted });
    }

    private static async Task<IResult> ConfirmEmail(ConfirmEmailRequest req, UserManager<AppUser> users)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var user = Guid.TryParse(req.UserId, out var id) ? await users.FindByIdAsync(id.ToString()) : null;
        if (user is null || DecodeToken(req.Token) is not { } token) return ApiResults.BadRequest("This verification link is invalid or has expired.");
        if (user.EmailConfirmed) return Results.Ok(new { message = "Your email is already verified. You can sign in." });
        var result = await users.ConfirmEmailAsync(user, token);
        return result.Succeeded
            ? Results.Ok(new { message = "Your email has been verified. You can now sign in." })
            : ApiResults.BadRequest("This verification link is invalid or has expired.");
    }

    private static async Task<IResult> ResendVerification(EmailRequest req, UserManager<AppUser> users, MedoraDbContext db,
        IEmailSender email, IOptions<MedoraAuthOptions> opt)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var user = await users.FindByEmailAsync(req.Email.Trim());
        if (user is { EmailConfirmed: false, IsActive: true } && await users.HasPasswordAsync(user))
            await SendVerificationAsync(user, users, db, email, opt.Value, respectCooldown: true);
        return Results.Accepted(value: new { message = GenericAccepted });
    }

    private static async Task SendVerificationAsync(AppUser user, UserManager<AppUser> users, MedoraDbContext db,
        IEmailSender email, MedoraAuthOptions opt, bool respectCooldown)
    {
        const string subject = "Verify your Medora email address";
        if (respectCooldown && opt.ResendCooldownSeconds > 0)
        {
            var since = DateTime.UtcNow.AddSeconds(-opt.ResendCooldownSeconds);
            if (await db.OutboundMessages.AnyAsync(m => m.Recipient == user.Email && m.Subject == subject && m.CreatedAtUtc > since))
                return; // silently throttled — the response is the same either way
        }
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var link = $"{opt.FrontendBaseUrl}/verify-email?userId={user.Id}&token={EncodeToken(token)}";
        await email.SendAsync(new EmailMessage(user.Email!, subject,
            SafeBody: $"Hello {user.FirstName}, please verify your email address to activate your Medora account. [verification link sent — not stored in the log]",
            SensitiveBody: $"Hello {user.FirstName},\n\nPlease verify your email address to activate your Medora account:\n{link}\n\nThis link expires in {opt.EmailConfirmationTokenHours:0.#} hours."));
    }

    // ---------- Login / logout / me ----------

    private static async Task<IResult> Login(LoginRequest req, HttpContext ctx, UserManager<AppUser> users,
        SignInManager<AppUser> signIn, IAntiforgery af)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var invalidCredentials = Results.Problem(statusCode: 401, title: "Invalid email or password.");
        var user = await users.FindByEmailAsync(req.Email.Trim());
        if (user is null) return invalidCredentials;

        var result = await signIn.CheckPasswordSignInAsync(user, req.Password, lockoutOnFailure: true);
        if (result.IsLockedOut)
            return Results.Problem(statusCode: 423, title: "Your account is temporarily locked after too many failed attempts. Try again in 15 minutes or reset your password.");
        if (result.IsNotAllowed)
        {
            // Unconfirmed email. Only reveal this when the password is correct; otherwise count it as a failure.
            if (await users.CheckPasswordAsync(user, req.Password))
                return Results.Problem(statusCode: 403, title: "Please verify your email address before signing in.",
                    extensions: new Dictionary<string, object?> { ["code"] = "email_not_confirmed" });
            await users.AccessFailedAsync(user);
            return invalidCredentials;
        }
        if (!result.Succeeded) return invalidCredentials;
        if (!user.IsActive)
            return Results.Problem(statusCode: 403, title: "This account has been deactivated. Please contact the clinic reception.",
                extensions: new Dictionary<string, object?> { ["code"] = "account_deactivated" });

        await signIn.SignInAsync(user, isPersistent: req.RememberMe);
        // Antiforgery tokens are bound to the signed-in identity, so issue a fresh one for the new session.
        ctx.User = await signIn.CreateUserPrincipalAsync(user);
        IssueXsrfCookie(ctx, af);
        return Results.Ok(await ToMeAsync(user, users));
    }

    private static async Task<IResult> Logout(HttpContext ctx, SignInManager<AppUser> signIn, IAntiforgery af)
    {
        await signIn.SignOutAsync();
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity());
        IssueXsrfCookie(ctx, af);
        return Results.NoContent();
    }

    private static async Task<IResult> Me(ClaimsPrincipal principal, UserManager<AppUser> users)
    {
        var user = await users.FindByIdAsync(principal.UserId().ToString());
        return user is null ? Results.Unauthorized() : Results.Ok(await ToMeAsync(user, users));
    }

    // ---------- Password reset / change ----------

    private static async Task<IResult> ForgotPassword(EmailRequest req, UserManager<AppUser> users, IEmailSender email,
        IOptions<MedoraAuthOptions> opt)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var user = await users.FindByEmailAsync(req.Email.Trim());
        if (user is { EmailConfirmed: true, IsActive: true })
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var link = $"{opt.Value.FrontendBaseUrl}/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={EncodeToken(token)}";
            await email.SendAsync(new EmailMessage(user.Email!, "Reset your Medora password",
                SafeBody: $"Hello {user.FirstName}, a password reset was requested for your Medora account. [reset link sent — not stored in the log]",
                SensitiveBody: $"Hello {user.FirstName},\n\nUse this link to choose a new password:\n{link}\n\nThe link expires in {opt.Value.PasswordResetTokenHours * 60:0} minutes. If you did not request this, ignore this email."));
        }
        return Results.Accepted(value: new { message = GenericAccepted });
    }

    private static async Task<IResult> ResetPassword(ResetPasswordRequest req, UserManager<AppUser> users)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var user = await users.FindByEmailAsync(req.Email.Trim());
        if (user is null || !user.IsActive || DecodeToken(req.Token) is not { } token)
            return ApiResults.BadRequest("This reset link is invalid or has expired.");
        var result = await users.ResetPasswordAsync(user, token, req.NewPassword);
        if (!result.Succeeded)
            return result.Errors.Any(e => e.Code == "InvalidToken")
                ? ApiResults.BadRequest("This reset link is invalid or has expired.")
                : ApiResults.Identity(result);
        // The security stamp changed: the token is now used up and all other sessions are signed out.
        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        return Results.Ok(new { message = "Your password has been reset. You can now sign in." });
    }

    private static async Task<IResult> ChangePassword(ChangePasswordRequest req, ClaimsPrincipal principal,
        UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var user = await users.FindByIdAsync(principal.UserId().ToString());
        if (user is null) return Results.Unauthorized();
        var result = await users.ChangePasswordAsync(user, req.CurrentPassword, req.NewPassword);
        if (!result.Succeeded) return ApiResults.Identity(result);
        await signIn.RefreshSignInAsync(user);
        return Results.Ok(new { message = "Your password has been changed." });
    }

    // ---------- Doctor invitation (activation + the ONLY time the doctor's password is set) ----------

    /// <summary>
    /// The doctor account was created by an Admin WITHOUT a password. This single step verifies the invitation token,
    /// confirms the email address (the link proves ownership) and sets the doctor's own password, in one database save.
    /// </summary>
    private static async Task<IResult> AcceptInvitation(AcceptInvitationRequest req, UserManager<AppUser> users)
    {
        if (ApiResults.Validate(req) is { } invalid) return invalid;
        var bad = ApiResults.BadRequest("This invitation link is invalid, has expired or has already been used.");
        var user = Guid.TryParse(req.UserId, out var id) ? await users.FindByIdAsync(id.ToString()) : null;
        if (user is null || !user.IsActive || DecodeToken(req.Token) is not { } token) return bad;
        if (!await users.IsInRoleAsync(user, Roles.Doctor)) return bad;   // invitations exist only for doctor accounts
        if (await users.HasPasswordAsync(user)) return bad;               // already activated → the link is used up
        if (!await users.VerifyUserTokenAsync(user, TokenProviderNames.Invitation, TokenProviderNames.InvitationPurpose, token)) return bad;

        // Set EmailConfirmed BEFORE AddPasswordAsync, so both are saved together by Identity's single update.
        // (Previously two separate saves: if the second had failed, the doctor would have had a password but an
        // unconfirmed email — unable to sign in, re-use the invitation or reset the password.)
        var wasConfirmed = user.EmailConfirmed;
        user.EmailConfirmed = true;
        var result = await users.AddPasswordAsync(user, req.Password); // hashes the password and rotates the security stamp → token single-use
        if (!result.Succeeded)
        {
            user.EmailConfirmed = wasConfirmed; // nothing was saved (e.g. the password broke the policy); keep the in-memory state honest
            return ApiResults.Identity(result);
        }
        return Results.Ok(new { message = "Your account is active and your password has been set. You can now sign in." });
    }

    // ---------- helpers ----------

    public static void IssueXsrfCookie(HttpContext ctx, IAntiforgery af)
    {
        var tokens = af.GetAndStoreTokens(ctx);
        ctx.Response.Cookies.Append("XSRF-TOKEN", tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false, // Angular must read it; it is useless without the HttpOnly antiforgery cookie
            Secure = true, SameSite = SameSiteMode.Strict, Path = "/", IsEssential = true,
        });
    }

    public static string EncodeToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    private static string? DecodeToken(string encoded)
    {
        try { return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encoded)); }
        catch (FormatException) { return null; }
    }

    private static async Task<MeResponse> ToMeAsync(AppUser u, UserManager<AppUser> users)
    {
        var roles = await users.GetRolesAsync(u);
        var role = roles.Contains(Roles.Admin) ? Roles.Admin : roles.Contains(Roles.Doctor) ? Roles.Doctor : Roles.Patient;
        return new MeResponse(u.Id, u.Email!, u.FirstName, u.LastName, role);
    }
}
