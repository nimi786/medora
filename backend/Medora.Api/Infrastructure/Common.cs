using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Medora.Api.Data;
using Medora.Api.Domain;
using Microsoft.AspNetCore.Identity;

namespace Medora.Api.Infrastructure;

public static class ClaimsExtensions
{
    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("No user id claim."));

    public static string Role(this ClaimsPrincipal user) =>
        user.IsInRole(Roles.Receptionist) ? Roles.Receptionist : user.IsInRole(Roles.Doctor) ? Roles.Doctor : Roles.Patient;
}

public static class Policies
{
    public const string Patient = "PatientOnly";
    public const string Doctor = "DoctorOnly";
    public const string Receptionist = "ReceptionistOnly";
    public const string Staff = "Staff"; // Doctor or Receptionist
}

public static class ApiResults
{
    public static IResult Validation(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    public static IResult Identity(IdentityResult r) =>
        Results.ValidationProblem(r.Errors.GroupBy(e => e.Code.Contains("Password") ? "password" : "general")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));

    public static IResult Conflict(string message) => Results.Problem(statusCode: 409, title: message);
    public static IResult BadRequest(string message) => Results.Problem(statusCode: 400, title: message);
    public static IResult Forbidden(string message = "You are not allowed to access this resource.") =>
        Results.Problem(statusCode: 403, title: message);
    public static IResult NotFound(string message = "Not found.") => Results.Problem(statusCode: 404, title: message);

    /// <summary>Server-side DataAnnotations validation for request DTOs.</summary>
    public static IResult? Validate(object dto)
    {
        var results = new List<ValidationResult>();
        if (Validator.TryValidateObject(dto, new ValidationContext(dto), results, validateAllProperties: true)) return null;
        return Results.ValidationProblem(results
            .SelectMany(r => (r.MemberNames.Any() ? r.MemberNames : ["general"]).Select(m => (m, r.ErrorMessage ?? "Invalid value.")))
            .GroupBy(x => char.ToLowerInvariant(x.Item1[0]) + x.Item1[1..])
            .ToDictionary(g => g.Key, g => g.Select(x => x.Item2).ToArray()));
    }
}

/// <summary>Persistent in-app notifications (FR-16).</summary>
public class NotificationService(MedoraDbContext db)
{
    public void Add(Guid userId, string type, string title, string message, int? appointmentId = null) =>
        db.Notifications.Add(new Notification { UserId = userId, Type = type, Title = title, Message = message, AppointmentId = appointmentId });
}

public class AuditService(MedoraDbContext db, IHttpContextAccessor http)
{
    public void Add(Guid? userId, string action, string entityType, string? entityId) =>
        db.AuditLogs.Add(new AuditLog
        {
            UserId = userId, Action = action, EntityType = entityType, EntityId = entityId,
            IpAddress = http.HttpContext?.Connection.RemoteIpAddress?.ToString(),
        });
}

public static class ClinicTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(5.5);
    public static DateTimeOffset ToClinic(DateTimeOffset t) => t.ToOffset(Offset);
    public static string Format(DateTimeOffset t) => ToClinic(t).ToString("dddd, d MMMM yyyy 'at' hh:mm tt");
}
