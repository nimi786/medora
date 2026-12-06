using System.ComponentModel.DataAnnotations;

namespace Medora.Api.Infrastructure;

/// <summary>Authentication settings (appsettings "Auth" section). Defaults are demo assumptions.</summary>
public class MedoraAuthOptions
{
    public const string Section = "Auth";

    [Range(0.0002, 168)] public double EmailConfirmationTokenHours { get; set; } = 24;
    [Range(0.01, 24)] public double PasswordResetTokenHours { get; set; } = 1;
    [Range(1, 336)] public double InvitationTokenHours { get; set; } = 72;
    /// <summary>Minimum seconds between two verification emails to the same address.</summary>
    [Range(0, 3600)] public int ResendCooldownSeconds { get; set; } = 60;
    /// <summary>Requests per minute per client IP for sensitive anonymous auth endpoints.</summary>
    [Range(1, 100000)] public int AuthRequestsPerMinute { get; set; } = 10;
    /// <summary>Base URL of the Angular app, used to build links in (simulated) emails.</summary>
    [Required] public string FrontendBaseUrl { get; set; } = "http://localhost:4200";
}
