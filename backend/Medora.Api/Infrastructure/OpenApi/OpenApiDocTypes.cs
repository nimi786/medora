using Medora.Api.Features.Appointments;

namespace Medora.Api.Infrastructure.OpenApi;

// DOCUMENTATION-ONLY response shapes.
// Some endpoints return anonymous objects (for example `new { message }`). These records describe exactly the JSON those
// endpoints already produce (camelCase property names), so the OpenAPI document can show a schema. They are used ONLY
// for OpenAPI metadata and are never returned by the API. Changing them does not change any runtime response.

/// <summary>`{ "message": "..." }` returned by several auth, invitation and reminder endpoints.</summary>
public record MessageResponse(string Message);

/// <summary>Returned by POST /api/doctors/invitations (201 Created).</summary>
public record DoctorInvitationCreatedResponse(int Id, string Message);

/// <summary>Returned by GET /api/notifications/unread-count.</summary>
public record UnreadCountResponse(int Count);

/// <summary>Returned by POST /api/users/{userId}/activate and /deactivate.</summary>
public record UserStatusResponse(Guid UserId, bool IsActive);

/// <summary>Returned by GET /api/dashboard/patient.</summary>
public record PatientDashboardResponse(string FirstName, int Upcoming, int Completed, int UnreadNotifications,
    DateTimeOffset ClinicTime, AppointmentDto? NextAppointment);

/// <summary>Returned by GET /api/dashboard/doctor.</summary>
public record DoctorDashboardResponse(int DoctorId, string FirstName, string LastName, string Specialization, int TodayTotal,
    int Waiting, int Completed, int UpcomingWeek, int OnlineToday, int OnlineWithoutLink, int UnreadNotifications,
    AppointmentDto[] Today);

/// <summary>Returned by GET /api/dashboard/admin.</summary>
public record AdminDashboardResponse(DateTimeOffset ClinicTime, int Total, int AwaitingArrival, int OnlineToday,
    int OnlineWithoutLink, int CheckedIn, int Completed, int Cancelled, int Unpaid, decimal RevenueToday, int ActiveDoctors,
    int Patients, AppointmentDto[] Today);

public record StatusCount(string Status, int Count);
public record DoctorReportRow(int DoctorId, string Doctor, string Specialization, int Total, int Completed, int Cancelled, int NoShow, decimal Revenue);
public record PatientActivityRow(int PatientId, string Patient, int Visits, int Booked, int Cancelled, int NoShow, DateTimeOffset LastAppointment);
public record PaymentMethodRow(string Method, int Count, decimal Amount);
/// <summary>Admin only; `null` for doctors.</summary>
public record PaymentSummary(string Currency, decimal Collected, decimal Refunded, PaymentMethodRow[] ByMethod, int FailedAttempts, int UnpaidAppointments);
public record ChannelCount(string Channel, int Count);
public record ConsultationTypeCount(string Type, int Count, int Completed);
public record ScheduleRow(int DoctorId, string Doctor, string Day, string Start, string End, int SlotMinutes);

/// <summary>Returned by GET /api/reports/summary.</summary>
public record ReportSummaryResponse(DateTimeOffset From, DateTimeOffset To, int Total, StatusCount[] ByStatus,
    DoctorReportRow[] ByDoctor, PatientActivityRow[] PatientActivity, PaymentSummary? Payments, ChannelCount[] ByChannel,
    ConsultationTypeCount[] ByConsultationType, ScheduleRow[] Schedules);
