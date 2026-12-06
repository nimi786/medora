using Medora.Api.Data;
using Medora.Api.Domain;
using Medora.Api.Features.Appointments;
using Medora.Api.Infrastructure;
using Medora.Api.Infrastructure.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Medora.Api.Features.Operations;

/// <summary>
/// Scheduled background service (FR-16/17): sends in-app + SIMULATED email/SMS reminders at the configured offsets
/// (default 24 h and 2 h before). Idempotent: each reminder has a unique ReminderKey enforced by a unique index.
/// </summary>
public class ReminderService(IServiceScopeFactory scopes, IOptions<ClinicOptions> clinic, ILogger<ReminderService> log, IConfiguration config)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!config.GetValue("Reminders:Enabled", true)) return;
        var interval = TimeSpan.FromSeconds(config.GetValue("Reminders:IntervalSeconds", 300));
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken).ContinueWith(_ => { });
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning(ex, "Reminder run failed; will retry."); }
            try { await Task.Delay(interval, stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }

    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MedoraDbContext>();
        var email = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var sms = scope.ServiceProvider.GetRequiredService<ISmsSender>();
        var now = DateTimeOffset.UtcNow;
        var sent = 0;
        foreach (var hours in clinic.Value.ReminderOffsetsHours.OrderByDescending(h => h))
        {
            var horizon = now.AddHours(hours);
            var due = await AppointmentEndpoints.WithDetails(db).AsNoTracking()
                .Where(a => a.Status == AppointmentStatus.Confirmed && a.StartAt > now && a.StartAt <= horizon).ToListAsync(ct);
            foreach (var a in due)
            {
                var key = $"appt:{a.Id}:{hours}h";
                if (await db.OutboundMessages.AnyAsync(m => m.ReminderKey == key + ":email", ct)) continue;
                var text = Reminders.Text(a, clinic.Value);
                try
                {
                    db.Notifications.Add(new Notification { UserId = a.Patient.UserId, Type = "AppointmentReminder", Title = "Appointment reminder", Message = text, AppointmentId = a.Id });
                    await db.SaveChangesAsync(ct);
                    await email.SendAsync(new EmailMessage(a.Patient.User.Email!, $"Reminder – {a.Reference}", text, AppointmentId: a.Id, ReminderKey: key + ":email"), ct);
                    if (!string.IsNullOrWhiteSpace(a.Patient.User.PhoneNumber))
                        await sms.SendAsync(a.Patient.User.PhoneNumber!, text, a.Id, key + ":sms", ct);
                    sent++;
                }
                catch (DbUpdateException) { db.ChangeTracker.Clear(); } // another run already logged it (unique ReminderKey)
            }
        }
        if (sent > 0) log.LogInformation("Sent {Count} simulated appointment reminders.", sent);
        return sent;
    }
}
