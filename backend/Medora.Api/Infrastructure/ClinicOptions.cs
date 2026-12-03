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

    public TimeZoneInfo TimeZone => TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);

    /// <summary>Current clinic-local time (Asia/Colombo, +05:30).</summary>
    public DateTimeOffset ClinicNow(TimeProvider clock) => TimeZoneInfo.ConvertTime(clock.GetUtcNow(), TimeZone);
}
