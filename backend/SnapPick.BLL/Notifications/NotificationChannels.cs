using System.Net.Mail;
using SnapPick.Common.Entities;
using SnapPick.DAL;

namespace SnapPick.BLL.Notifications;

// Strategy pattern for notifications: each channel is a strategy that knows whether it can reach a person
// and how to deliver a message to them. NotificationService picks every channel that can reach each recipient,
// so adding SMS or push later means adding one class, without touching the notification rules.

/// <summary>Who a notification is for. ClientId is set when the person has a Snappick account.</summary>
public record NotificationRecipient(string Name, string? Email, int? ClientId);

/// <summary>One message for one recipient. ActionUrl is the page the message points to (tracking, account).</summary>
public record NotificationMessage(
    NotificationRecipient To, string EventName, string Subject, string Text,
    int? ParcelId = null, string? TrackingNumber = null, string? PickupCode = null, string? ActionUrl = null, string? ActionLabel = null);

public interface INotificationChannel
{
    string Name { get; }
    bool CanDeliver(NotificationRecipient to);
    void Deliver(NotificationMessage message);
}

/// <summary>In the Snappick portal (bell icon). Only for people with an account.</summary>
public sealed class InAppNotificationChannel(AppDbContext db) : INotificationChannel
{
    public string Name => "In-app";

    public bool CanDeliver(NotificationRecipient to) => to.ClientId is not null;

    public void Deliver(NotificationMessage m) => db.Notifications.Add(new Notification
    {
        ClientId = m.To.ClientId!.Value, ParcelId = m.ParcelId, Message = m.Text, SentAt = DateTime.UtcNow
    });
}

/// <summary>
/// Email, for account holders and for recipients without an account. The message is written to the outbox in the
/// same transaction as the change that caused it; EmailOutboxJob sends it.
/// </summary>
public sealed class EmailNotificationChannel(AppDbContext db, EmailTemplates templates, IConfiguration config) : INotificationChannel
{
    public string Name => "Email";

    public bool CanDeliver(NotificationRecipient to) =>
        config.GetValue("Email:Enabled", true) && MailAddress.TryCreate(to.Email, out _);

    public void Deliver(NotificationMessage m)
    {
        var now = DateTime.UtcNow;
        db.EmailMessages.Add(new EmailMessage
        {
            ToAddress = m.To.Email!, ToName = m.To.Name, Subject = m.Subject,
            HtmlBody = templates.Html(m), TextBody = templates.Text(m),
            ParcelId = m.ParcelId, EventName = m.EventName,
            Status = EmailStatus.Pending, CreatedAt = now, NextAttemptAt = now
        });
    }
}
