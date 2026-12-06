using System.ComponentModel.DataAnnotations;

namespace Medora.Api.Infrastructure;

/// <summary>
/// Clinic business rules. The defaults are DEMONSTRATION ASSUMPTIONS (decision D8),
/// not confirmed Ganesa Meds policy, and can be changed in appsettings.json.
/// </summary>
public class ClinicOptions
{
    public const string Section = "Clinic";

    [Required] public string TimeZoneId { get; set; } = "Asia/Colombo";
    [Range(15, 60)] public int DefaultSlotMinutes { get; set; } = 30;
    [Range(0, 72)] public int PatientChangeCutoffHours { get; set; } = 2;
    [MinLength(1)] public int[] ReminderOffsetsHours { get; set; } = [24, 2];

    // ---- Online consultation (decision D17): external Zoom meeting links, no Zoom API, SDK or credentials ----
    /// <summary>When false, new Online bookings are refused (existing online appointments keep working).</summary>
    public bool OnlineConsultationEnabled { get; set; } = true;
    /// <summary>Joining opens this many minutes before the start time.</summary>
    [Range(0, 60)] public int OnlineJoinOpensMinutesBefore { get; set; } = 15;
    /// <summary>Joining closes this many minutes after the scheduled end time.</summary>
    [Range(0, 120)] public int OnlineJoinClosesMinutesAfterEnd { get; set; } = 30;
    /// <summary>Approved meeting hosts: the domain itself or any subdomain (e.g. us05web.zoom.us). HTTPS only.</summary>
    [MinLength(1)] public string[] MeetingLinkAllowedHosts { get; set; } = ["zoom.us"];

    public TimeZoneInfo TimeZone => TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);

    /// <summary>Current clinic-local time (Asia/Colombo, +05:30).</summary>
    public DateTimeOffset ClinicNow(TimeProvider clock) => TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZone);
}
