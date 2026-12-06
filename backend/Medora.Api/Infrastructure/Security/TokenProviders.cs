using Medora.Api.Domain;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Medora.Api.Infrastructure.Security;

/// <summary>
/// Separate Identity token providers so each token type has its own lifetime and purpose.
/// All are Data Protection tokens bound to the user's security stamp, so they become invalid as soon
/// as the stamp changes (for example after the password is set or reset), which makes them single-use.
/// </summary>
public static class TokenProviderNames
{
    public const string EmailConfirmation = "MedoraEmailConfirmation";
    public const string PasswordReset = "MedoraPasswordReset";
    public const string Invitation = "MedoraInvitation";
    public const string InvitationPurpose = "DoctorInvitation";
}

public class EmailConfirmationTokenOptions : DataProtectionTokenProviderOptions
{
    public EmailConfirmationTokenOptions() { Name = TokenProviderNames.EmailConfirmation; TokenLifespan = TimeSpan.FromHours(24); }
}
public class PasswordResetTokenOptions : DataProtectionTokenProviderOptions
{
    public PasswordResetTokenOptions() { Name = TokenProviderNames.PasswordReset; TokenLifespan = TimeSpan.FromHours(1); }
}
public class InvitationTokenOptions : DataProtectionTokenProviderOptions
{
    public InvitationTokenOptions() { Name = TokenProviderNames.Invitation; TokenLifespan = TimeSpan.FromHours(72); }
}

public class EmailConfirmationTokenProvider(IDataProtectionProvider dp, IOptions<EmailConfirmationTokenOptions> o, ILogger<DataProtectorTokenProvider<AppUser>> l)
    : DataProtectorTokenProvider<AppUser>(dp, o, l);
public class PasswordResetTokenProvider(IDataProtectionProvider dp, IOptions<PasswordResetTokenOptions> o, ILogger<DataProtectorTokenProvider<AppUser>> l)
    : DataProtectorTokenProvider<AppUser>(dp, o, l);
public class InvitationTokenProvider(IDataProtectionProvider dp, IOptions<InvitationTokenOptions> o, ILogger<DataProtectorTokenProvider<AppUser>> l)
    : DataProtectorTokenProvider<AppUser>(dp, o, l);
