using System.Net;
using System.Threading.RateLimiting;
using Medora.Api.Data;
using Medora.Api.Domain;
using Medora.Api.Features.Appointments;
using Medora.Api.Features.Auth;
using Medora.Api.Features.Directory;
using Medora.Api.Features.Health;
using Medora.Api.Features.Operations;
using Medora.Api.Features.Scheduling;
using Medora.Api.Infrastructure;
using Medora.Api.Infrastructure.Messaging;
using Medora.Api.Infrastructure.OpenApi;
using Medora.Api.Infrastructure.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// ---------- Configuration ----------
builder.Services.AddOptions<ClinicOptions>().Bind(builder.Configuration.GetSection(ClinicOptions.Section)).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<MedoraAuthOptions>().Bind(builder.Configuration.GetSection(MedoraAuthOptions.Section)).ValidateDataAnnotations().ValidateOnStart();
var authOptions = builder.Configuration.GetSection(MedoraAuthOptions.Section).Get<MedoraAuthOptions>() ?? new MedoraAuthOptions();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpContextAccessor();

// ---------- Data Protection (D9): keys persisted OUTSIDE the repository ----------
var keyDir = builder.Configuration["DataProtection:KeyDirectory"];
if (string.IsNullOrWhiteSpace(keyDir))
    keyDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Medora", "keys");
builder.Services.AddDataProtection().SetApplicationName("Medora").PersistKeysToFileSystem(new DirectoryInfo(keyDir));

// ---------- Database (D1): SQL Server LocalDB 2019, compatibility level 150 ----------
var connectionString = builder.Configuration.GetConnectionString("Medora")
    ?? throw new InvalidOperationException("Connection string 'Medora' is not configured.");
builder.Services.AddDbContext<MedoraDbContext>(o => o.UseSqlServer(connectionString, sql => sql.UseCompatibilityLevel(150)));

// ---------- Identity (D3): password hashing (PBKDF2), lockout, confirmed email ----------
builder.Services.AddIdentityCore<AppUser>(o =>
    {
        o.Password.RequiredLength = 8; o.Password.RequireDigit = true; o.Password.RequireLowercase = true;
        o.Password.RequireUppercase = true; o.Password.RequireNonAlphanumeric = false;
        o.Lockout.MaxFailedAccessAttempts = 5; o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15); o.Lockout.AllowedForNewUsers = true;
        o.User.RequireUniqueEmail = true;
        o.SignIn.RequireConfirmedEmail = true;
        o.Tokens.EmailConfirmationTokenProvider = TokenProviderNames.EmailConfirmation;
        o.Tokens.PasswordResetTokenProvider = TokenProviderNames.PasswordReset;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<MedoraDbContext>()
    .AddSignInManager()
    .AddTokenProvider<EmailConfirmationTokenProvider>(TokenProviderNames.EmailConfirmation)
    .AddTokenProvider<PasswordResetTokenProvider>(TokenProviderNames.PasswordReset)
    .AddTokenProvider<InvitationTokenProvider>(TokenProviderNames.Invitation);
builder.Services.Configure<EmailConfirmationTokenOptions>(o => o.TokenLifespan = TimeSpan.FromHours(authOptions.EmailConfirmationTokenHours));
builder.Services.Configure<PasswordResetTokenOptions>(o => o.TokenLifespan = TimeSpan.FromHours(authOptions.PasswordResetTokenHours));
builder.Services.Configure<InvitationTokenOptions>(o => o.TokenLifespan = TimeSpan.FromHours(authOptions.InvitationTokenHours));

// Validate the security stamp on EVERY request, so deactivation / password reset revoke existing sessions immediately.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero);
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "Medora.Auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
    o.Events.OnValidatePrincipal = async ctx =>
    {
        await SecurityStampValidator.ValidatePrincipalAsync(ctx);
        if (ctx.Principal?.Identity?.IsAuthenticated != true) return;
        // Deactivated accounts lose access to every protected resource, including existing sessions.
        var users = ctx.HttpContext.RequestServices.GetRequiredService<UserManager<AppUser>>();
        var user = await users.GetUserAsync(ctx.Principal);
        if (user is null || !user.IsActive)
        {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        }
    };
});

// ---------- Antiforgery (D3): validated server-side on every unsafe API request ----------
builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = "X-XSRF-TOKEN";
    o.Cookie.Name = "Medora.Antiforgery";
    o.Cookie.HttpOnly = true;
    o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    o.Cookie.SameSite = SameSiteMode.Strict;
});

// ---------- Authorization: exactly three roles, fallback = authenticated ----------
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy(Policies.Patient, p => p.RequireRole(Roles.Patient))
    .AddPolicy(Policies.Doctor, p => p.RequireRole(Roles.Doctor))
    .AddPolicy(Policies.Admin, p => p.RequireRole(Roles.Admin))
    .AddPolicy(Policies.Staff, p => p.RequireRole(Roles.Doctor, Roles.Admin));

// ---------- Rate limiting for sensitive anonymous auth endpoints ----------
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(AuthEndpoints.RateLimitPolicy, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authOptions.AuthRequestsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

// ---------- Application services ----------
builder.Services.AddScoped<SlotService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddSingleton<DevMailbox>();
builder.Services.AddScoped<IEmailSender, SimulatedEmailSender>();
builder.Services.AddScoped<ISmsSender, SimulatedSmsSender>();
builder.Services.AddScoped<DemoDataSeeder>();
builder.Services.AddSingleton<ReminderService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ReminderService>());
builder.Services.AddProblemDetails();
// OpenAPI document + metadata (served in Development only, see below).
builder.Services.AddMedoraOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseHttpsRedirection();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers.XFrameOptions = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    ctx.Response.Headers.CacheControl = "no-store";
    await next();
});
// DEVELOPMENT ONLY: Swagger UI at /swagger (static UI files; it reads /openapi/v1.json). Registered before authorization
// so the fallback "authenticated user" policy does not block the UI page itself. Every /api endpoint keeps its own
// authentication, authorization and antiforgery checks unchanged.
if (app.Environment.IsDevelopment()) app.UseMedoraSwaggerUi();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();

var api = app.MapGroup("/api");
// Server-side antiforgery validation for every state-changing API request (not only forms).
api.AddEndpointFilter(async (ctx, next) =>
{
    var http = ctx.HttpContext;
    if (HttpMethods.IsPost(http.Request.Method) || HttpMethods.IsPut(http.Request.Method)
        || HttpMethods.IsPatch(http.Request.Method) || HttpMethods.IsDelete(http.Request.Method))
    {
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException)
        {
            return Results.Problem(statusCode: 400, title: "Missing or invalid antiforgery token. Refresh the page and try again.",
                extensions: new Dictionary<string, object?> { ["code"] = "antiforgery" });
        }
    }
    return await next(ctx);
});
api.MapHealthEndpoints();
api.MapAuthEndpoints();
api.MapAppointmentEndpoints();
api.MapOnlineConsultationEndpoints();
api.MapDirectoryEndpoints();
api.MapOperationsEndpoints();

// ---------- DEVELOPMENT-ONLY simulated mailbox ----------
// Mapped only in the Development environment, only when DevMailbox:Enabled = true, and only answers requests
// from the local machine. It shows one-time links so the email-verification workflow can be demonstrated
// without a real mail server. In any other environment the route does not exist (404).
if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("DevMailbox:Enabled"))
{
    api.MapGet("/dev/mailbox", (HttpContext ctx, DevMailbox mailbox, string? to) =>
    {
        var ip = ctx.Connection.RemoteIpAddress;
        if (ip is null || !IPAddress.IsLoopback(ip)) return Results.NotFound();
        return Results.Ok(new { notice = "DEVELOPMENT MAILBOX — simulated emails, never delivered. Not available in production.", messages = mailbox.Latest(50, to) });
    }).AllowAnonymous().ExcludeFromDescription();
}

// ---------- Idempotent fictional demo data (Development only, password from user-secrets) ----------
if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("DemoData:SeedOnStartup"))
{
    var password = app.Configuration["DemoData:Password"];
    if (string.IsNullOrWhiteSpace(password))
        app.Logger.LogWarning("Demo data not seeded: set the demo password with 'dotnet user-secrets set DemoData:Password <value> --project backend/Medora.Api'.");
    else
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync(password, includeAppointments: true);
    }
}

app.Run();

/// <summary>Exposed for WebApplicationFactory in integration tests.</summary>
public partial class Program;
