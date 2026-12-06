using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Medora.Api.Data;
using Medora.Api.Domain;
using Medora.Api.Features.Scheduling;
using Medora.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Medora.Api.Features.Appointments;

public class MeetingLinkRequest { [Required, MaxLength(500)] public string Url { get; set; } = ""; }

/// <summary>What staff see about a link. The URL itself is only included for the assigned doctor.</summary>
public record MeetingLinkInfo(int AppointmentId, bool HasLink, string? Host, DateTimeOffset? UpdatedAt, string? Url);

/// <summary>Returned to the patient or assigned doctor when they join during the join window.</summary>
public record JoinInfo(int AppointmentId, string Url, string Provider, DateTimeOffset OpensAt, DateTimeOffset ClosesAt,
    string PaymentStatus, string Notice);

/// <summary>
/// Validates an external meeting link (decision D17): absolute HTTPS URL, approved Zoom host (or a subdomain of it),
/// default port, no user name/password part, no fragment, and a normal Zoom join path. Nothing is generated here:
/// Medora only stores a link that a doctor or Admin created in Zoom.
/// </summary>
public static partial class MeetingLinkValidator
{
    public const int MaxLength = 500;

    [GeneratedRegex(@"^/(?:j|w)/\d{9,11}/?$|^/my/[A-Za-z0-9._-]{1,64}/?$")]
    private static partial Regex ZoomPath();

    [GeneratedRegex(@"^[A-Za-z0-9._~=&%-]{0,300}$")]
    private static partial Regex SafeQuery();

    /// <summary>Returns the normalised URL, or null with a user-facing reason (the reason never repeats the URL).</summary>
    public static string? Normalize(string? input, IReadOnlyCollection<string> allowedHosts, out string? error)
    {
        error = null;
        var text = input?.Trim() ?? "";
        if (text.Length == 0) { error = "Enter the Zoom meeting link."; return null; }
        if (text.Length > MaxLength) { error = $"The meeting link must be at most {MaxLength} characters."; return null; }
        if (text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) { error = "The meeting link must not contain spaces."; return null; }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) { error = "Enter a complete link that starts with https://"; return null; }
        if (uri.Scheme != Uri.UriSchemeHttps) { error = "Only secure (https://) meeting links are allowed."; return null; }
        if (!string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.Fragment) || uri.HostNameType != UriHostNameType.Dns)
        { error = "This meeting link format is not allowed."; return null; }

        var host = uri.IdnHost.ToLowerInvariant();
        if (!allowedHosts.Any(h => host == h.ToLowerInvariant() || host.EndsWith("." + h.ToLowerInvariant(), StringComparison.Ordinal)))
        { error = $"Only Zoom meeting links are allowed ({string.Join(", ", allowedHosts)})."; return null; }
        if (!ZoomPath().IsMatch(uri.AbsolutePath)) { error = "This does not look like a Zoom meeting link (for example https://zoom.us/j/1234567890)."; return null; }
        // Checked on the text as entered: Uri would percent-encode characters such as < > " and hide them.
        var q = text.IndexOf('?');
        if (q >= 0 && !SafeQuery().IsMatch(text[(q + 1)..])) { error = "The meeting link contains unsupported characters."; return null; }
        return uri.AbsoluteUri;
    }

    public static string? HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.IdnHost : null;
}

/// <summary>
/// Online consultation endpoints (decision D17, Option A: external Zoom meeting links).
/// Authorization is enforced here, on the server:
///  • set / remove a link: the ASSIGNED doctor or an Admin (Admins manage links but cannot read them back or join);
///  • read the link for editing: the assigned doctor only (Admins get "has link / host / updated" metadata);
///  • join: the patient of the appointment or the assigned doctor, only while the join window is open.
/// The URL never appears in lists, dashboards, reports, CSV exports, notifications, emails, audit rows or logs.
/// </summary>
public static class OnlineConsultationEndpoints
{
    public static void MapOnlineConsultationEndpoints(this RouteGroupBuilder api)
    {
        var g = api.MapGroup("/appointments").WithTags("Online consultation");
        g.MapGet("/{id:int}/meeting-link", GetLink).RequireAuthorization(Policies.Staff);
        g.MapPut("/{id:int}/meeting-link", SetLink).RequireAuthorization(Policies.Staff);
        g.MapDelete("/{id:int}/meeting-link", RemoveLink).RequireAuthorization(Policies.Staff);
        g.MapPost("/{id:int}/join", Join).RequireAuthorization(p => p.RequireRole(Roles.Patient, Roles.Doctor));
    }

    /// <summary>Join window for an online appointment, in clinic time.</summary>
    public static (DateTimeOffset opens, DateTimeOffset closes) JoinWindow(Appointment a, ClinicOptions o) =>
        (ClinicTime.ToClinic(a.StartAt).AddMinutes(-o.OnlineJoinOpensMinutesBefore), ClinicTime.ToClinic(a.EndAt).AddMinutes(o.OnlineJoinClosesMinutesAfterEnd));

    private static async Task<IResult> GetLink(int id, ClaimsPrincipal user, MedoraDbContext db, AuditService audit)
    {
        var a = await db.Appointments.AsNoTracking().VisibleTo(user).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        if (a.ConsultationType != ConsultationType.Online) return ApiResults.Conflict("This is an in-person appointment; it has no meeting link.");
        var link = await db.AppointmentMeetingLinks.AsNoTracking().FirstOrDefaultAsync(x => x.AppointmentId == id);
        if (link is null) return Results.Ok(new MeetingLinkInfo(id, false, null, null, null));
        var isDoctor = user.IsInRole(Roles.Doctor);
        if (isDoctor)
        {
            audit.Add(user.UserId(), "MeetingLink.Read", nameof(Appointment), id.ToString());
            await db.SaveChangesAsync();
        }
        return Results.Ok(new MeetingLinkInfo(id, true, MeetingLinkValidator.HostOf(link.Url),
            ClinicTime.ToClinic(new DateTimeOffset(link.UpdatedAtUtc, TimeSpan.Zero)), isDoctor ? link.Url : null));
    }

    private static async Task<IResult> SetLink(int id, MeetingLinkRequest req, ClaimsPrincipal user, MedoraDbContext db,
        NotificationService notify, AuditService audit, IOptions<ClinicOptions> clinic)
    {
        var url = MeetingLinkValidator.Normalize(req.Url, clinic.Value.MeetingLinkAllowedHosts, out var error);
        if (url is null) return ApiResults.Validation("url", error!);
        var a = await db.Appointments.Include(x => x.Patient).VisibleTo(user).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        if (a.ConsultationType != ConsultationType.Online) return ApiResults.Conflict("Meeting links can only be added to online consultations.");
        if (a.Status != AppointmentStatus.Confirmed) return ApiResults.Conflict("Meeting links can only be managed for confirmed appointments.");

        var link = await db.AppointmentMeetingLinks.FirstOrDefaultAsync(x => x.AppointmentId == id);
        var isNew = link is null;
        if (link is null) { link = new AppointmentMeetingLink { AppointmentId = id }; db.AppointmentMeetingLinks.Add(link); }
        link.Url = url; link.UpdatedAtUtc = DateTime.UtcNow; link.UpdatedByUserId = user.UserId();
        a.MeetingLinkUpdatedAtUtc = link.UpdatedAtUtc; a.UpdatedAtUtc = DateTime.UtcNow;
        // The notification says the link is ready, but never contains it: the patient joins from the appointment page.
        notify.Add(a.Patient.UserId, "MeetingLinkReady", isNew ? "Online consultation link ready" : "Online consultation link updated",
            $"The Zoom meeting link for your online consultation {a.Reference} on {ClinicTime.Format(a.StartAt)} is ready. Open the appointment in Medora to join (from {clinic.Value.OnlineJoinOpensMinutesBefore} minutes before the start time).", a.Id);
        audit.Add(user.UserId(), isNew ? "MeetingLink.Set" : "MeetingLink.Update", nameof(Appointment), id.ToString());
        await db.SaveChangesAsync();
        return Results.Ok(new MeetingLinkInfo(id, true, MeetingLinkValidator.HostOf(url),
            ClinicTime.ToClinic(new DateTimeOffset(link.UpdatedAtUtc, TimeSpan.Zero)), user.IsInRole(Roles.Doctor) ? url : null));
    }

    private static async Task<IResult> RemoveLink(int id, ClaimsPrincipal user, MedoraDbContext db, AuditService audit)
    {
        var a = await db.Appointments.VisibleTo(user).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        if (a.ConsultationType != ConsultationType.Online) return ApiResults.Conflict("This is an in-person appointment; it has no meeting link.");
        if (await RemoveLinkAsync(db, a)) audit.Add(user.UserId(), "MeetingLink.Remove", nameof(Appointment), id.ToString());
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> Join(int id, ClaimsPrincipal user, MedoraDbContext db, SlotService slots, AuditService audit, IOptions<ClinicOptions> clinic)
    {
        var a = await db.Appointments.AsNoTracking().Include(x => x.Payments).VisibleTo(user).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ApiResults.NotFound("Appointment not found.");
        if (a.ConsultationType != ConsultationType.Online) return ApiResults.Conflict("This is an in-person appointment. Please visit the clinic.");
        if (a.Status != AppointmentStatus.Confirmed) return ApiResults.Conflict("This consultation is no longer open for joining.");
        var (opens, closes) = JoinWindow(a, clinic.Value);
        var now = slots.Now;
        if (now < opens) return Problem409($"You can join from {opens:dddd, d MMMM yyyy 'at' hh:mm tt} (Sri Lanka time).", "join_not_open", opens, closes);
        if (now > closes) return Problem409("The time to join this consultation has passed.", "join_closed", opens, closes);
        var link = await db.AppointmentMeetingLinks.AsNoTracking().FirstOrDefaultAsync(x => x.AppointmentId == id);
        if (link is null) return Problem409("The doctor has not added the meeting link yet. Please try again shortly or contact the clinic.", "no_link", opens, closes);

        audit.Add(user.UserId(), "MeetingLink.Join", nameof(Appointment), id.ToString());
        await db.SaveChangesAsync();
        // Joining is allowed while payment is pending; the status is returned so it can be shown clearly (D17).
        var paymentStatus = a.Payments.Any(p => p.Status == PaymentStatus.Succeeded) ? "Paid" : "Pending";
        return Results.Ok(new JoinInfo(id, link.Url, "Zoom (external)", opens, closes, paymentStatus,
            "This opens an external Zoom meeting. Medora does not host or record the video."));
    }

    /// <summary>Deletes the stored link (if any) and clears the metadata. Caller saves. Returns true if a link existed.</summary>
    internal static async Task<bool> RemoveLinkAsync(MedoraDbContext db, Appointment a)
    {
        var link = await db.AppointmentMeetingLinks.FirstOrDefaultAsync(x => x.AppointmentId == a.Id);
        a.MeetingLinkUpdatedAtUtc = null;
        if (link is null) return false;
        db.AppointmentMeetingLinks.Remove(link);
        return true;
    }

    private static IResult Problem409(string title, string code, DateTimeOffset opens, DateTimeOffset closes) =>
        Results.Problem(statusCode: 409, title: title,
            extensions: new Dictionary<string, object?> { ["code"] = code, ["opensAt"] = opens, ["closesAt"] = closes });
}
