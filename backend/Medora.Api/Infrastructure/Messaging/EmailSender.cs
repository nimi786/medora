using System.Collections.Concurrent;
using Medora.Api.Data;
using Medora.Api.Domain;

namespace Medora.Api.Infrastructure.Messaging;

/// <summary>An email as it would be delivered. <see cref="SensitiveBody"/> may contain one-time links/tokens.</summary>
public record EmailMessage(string To, string Subject, string SafeBody, string? SensitiveBody = null, int? AppointmentId = null, string? ReminderKey = null);

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

public interface ISmsSender
{
    Task SendAsync(string phone, string text, int? appointmentId = null, string? reminderKey = null, CancellationToken ct = default);
}

/// <summary>A captured simulated email, visible only in the development mailbox.</summary>
public record DevMailboxItem(Guid Id, DateTime SentAtUtc, string To, string Subject, string Body);

/// <summary>
/// In-memory development mailbox (decision D5 + Phase 3 requirement). It holds the full email body including
/// one-time links, so it is ONLY filled when "DevMailbox:Enabled" is true (Development/Testing) and is never
/// written to the database or to logs. Contents disappear when the API restarts.
/// </summary>
public class DevMailbox
{
    private readonly ConcurrentQueue<DevMailboxItem> _items = new();
    private const int Capacity = 200;

    public void Add(DevMailboxItem item)
    {
        _items.Enqueue(item);
        while (_items.Count > Capacity && _items.TryDequeue(out _)) { }
    }

    public IReadOnlyList<DevMailboxItem> Latest(int take = 50, string? to = null) =>
        _items.Reverse()
            .Where(i => to is null || string.Equals(i.To, to, StringComparison.OrdinalIgnoreCase))
            .Take(take).ToList();
}

/// <summary>
/// SIMULATED email delivery. Nothing leaves the machine. The database message log stores only the SAFE body
/// (no tokens), so receptionists viewing the log can never see verification or reset links.
/// </summary>
public class SimulatedEmailSender(MedoraDbContext db, DevMailbox mailbox, IConfiguration config) : IEmailSender
{
    public async Task SendAsync(EmailMessage m, CancellationToken ct = default)
    {
        db.OutboundMessages.Add(new OutboundMessage
        {
            Channel = MessageChannel.Email, Recipient = m.To, Subject = m.Subject, Body = Truncate(m.SafeBody, 2000),
            Status = MessageStatus.Sent, Provider = "Simulated", AppointmentId = m.AppointmentId, ReminderKey = m.ReminderKey,
            SentAtUtc = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(ct);

        if (config.GetValue<bool>("DevMailbox:Enabled"))
            mailbox.Add(new DevMailboxItem(Guid.NewGuid(), DateTime.UtcNow, m.To, m.Subject, m.SensitiveBody ?? m.SafeBody));
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}

/// <summary>SIMULATED SMS delivery — logged in the message log only.</summary>
public class SimulatedSmsSender(MedoraDbContext db) : ISmsSender
{
    public async Task SendAsync(string phone, string text, int? appointmentId = null, string? reminderKey = null, CancellationToken ct = default)
    {
        db.OutboundMessages.Add(new OutboundMessage
        {
            Channel = MessageChannel.Sms, Recipient = phone, Body = text.Length > 2000 ? text[..2000] : text,
            Status = MessageStatus.Sent, Provider = "Simulated", AppointmentId = appointmentId, ReminderKey = reminderKey,
            SentAtUtc = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(ct);
    }
}
