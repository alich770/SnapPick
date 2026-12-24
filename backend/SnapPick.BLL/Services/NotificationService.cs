using SnapPick.BLL.Notifications;
using SnapPick.Common.Entities;
using SnapPick.DAL;

namespace SnapPick.BLL.Services;

public enum NotificationEvent
{
    ShipmentCreated, DroppedOff, ArrivedAtPickupPoint, ReadyForPickup, PickupReminder,
    PickupExpired, ReturnedToSender, Collected, Damaged, Lost, Cancelled
}

// Notification rules (section 3.12): who is told what, for each event. How it reaches them is decided by the
// channel strategies (in the portal, by email, ...). The sender always hears about their parcel; the recipient is
// told by email (with the pickup code), and also in the portal when the email belongs to a Snappick account.
// Messages are added to the unit of work; the caller's SaveChanges stores them with the change itself.
public class NotificationService(AppDbContext db, IEnumerable<INotificationChannel> channels, EmailTemplates templates,
    ILogger<NotificationService> logger)
{
    private string Url(string path) => $"{templates.PublicUrl}{path}";

    public void Notify(Parcel p, NotificationEvent e, string? detail = null)
    {
        var point = p.PickupAgent?.PointName ?? "the pickup point";
        var dropoff = p.DropoffAgent?.PointName ?? "the drop-off point";
        var deadline = p.PickupDeadline?.ToString("dd MMM yyyy") ?? "";
        var n = p.TrackingNumber;
        var senderName = p.Sender?.FullName ?? "Someone";

        (string? subject, string? sender, string? recipient) = e switch
        {
            NotificationEvent.ShipmentCreated => ($"Shipment {n} booked",
                $"Shipment {n} is booked. Drop it off at {dropoff} with your QR label.",
                $"{senderName} is sending you parcel {n}. It will be delivered to {point}, and we'll email you the pickup code when it's ready."),
            NotificationEvent.DroppedOff => ($"Parcel {n} dropped off",
                $"Parcel {n} was dropped off at {dropoff} and is on its way.",
                $"Parcel {n} from {senderName} is on its way to {point}."),
            NotificationEvent.ArrivedAtPickupPoint => ($"Parcel {n} arrived at {point}",
                $"Parcel {n} arrived at {point}.",
                $"Parcel {n} arrived at {point}. It will be ready for pickup shortly."),
            NotificationEvent.ReadyForPickup => ($"Parcel {n} is ready for pickup",
                $"Parcel {n} is ready for pickup at {point}. The recipient has been sent the pickup code.",
                $"Your parcel {n} is ready at {point}. Collect it before {deadline} with the pickup code below."),
            NotificationEvent.PickupReminder => ($"Reminder: parcel {n} is waiting for you",
                $"Reminder: parcel {n} is still waiting at {point}. It must be collected before {deadline}.",
                $"Reminder: your parcel {n} is waiting at {point}. Collect it before {deadline}, or it goes back to the sender."),
            NotificationEvent.PickupExpired => ($"Parcel {n} wasn't collected",
                $"Parcel {n} wasn't collected in time and is being returned to you.",
                $"The pickup deadline for parcel {n} has passed. It's being returned to the sender."),
            NotificationEvent.ReturnedToSender => ($"Parcel {n} is back at {dropoff}",
                $"Parcel {n} is back at {dropoff}. You can collect it there.", null),
            NotificationEvent.Collected => ($"Parcel {n} was collected",
                $"Parcel {n} was collected by the recipient.",
                $"You collected parcel {n} at {point}. Thank you for using Snappick."),
            NotificationEvent.Damaged => ($"Parcel {n}: damage reported",
                $"Parcel {n} was reported damaged. Our operations team is handling it.{Detail(detail)}",
                $"Parcel {n} was reported damaged. Our operations team is handling it."),
            NotificationEvent.Lost => ($"Parcel {n}: reported lost",
                $"Parcel {n} is reported lost. Our operations team is looking into it.{Detail(detail)}",
                $"Parcel {n} is reported lost. Our operations team is looking into it."),
            NotificationEvent.Cancelled => ($"Shipment {n} cancelled",
                $"Shipment {n} was cancelled.",
                $"Shipment {n} from {senderName} was cancelled."),
            _ => (null, null, null),
        };
        if (subject is null) return;

        var track = Url($"/track/{n}");
        if (sender is not null)
        {
            var to = new NotificationRecipient(p.Sender?.FullName ?? "", p.Sender?.Email, p.SenderId);
            var (url, label) = e == NotificationEvent.ShipmentCreated
                ? (Url($"/client/parcels/{p.ParcelId}"), "View shipment and label")
                : (track, "Track the parcel");
            Send(new NotificationMessage(to, e.ToString(), subject, sender, p.ParcelId, n, ActionUrl: url, ActionLabel: label));
        }

        // A client who sends a parcel to their own email already got the sender message.
        var toSelf = p.RecipientId == p.SenderId || string.Equals(p.RecipientEmail, p.Sender?.Email, StringComparison.OrdinalIgnoreCase);
        if (recipient is not null && !toSelf)
        {
            var to = new NotificationRecipient(p.RecipientName, p.RecipientEmail, p.RecipientId);
            var code = e is NotificationEvent.ReadyForPickup or NotificationEvent.PickupReminder ? PickupCode(p) : null;
            Send(new NotificationMessage(to, e.ToString(), subject, recipient, p.ParcelId, n, code, track, "Track your parcel"));
        }
    }

    /// <summary>Welcome message after sign-up, telling the new client about parcels already sent to their email.</summary>
    public void Welcome(Client client, int linkedParcels)
    {
        var text = linkedParcels == 0
            ? "Your Snappick account is ready. Send a parcel, or track the ones coming to you."
            : $"Your Snappick account is ready. We found {linkedParcels} parcel{(linkedParcels == 1 ? "" : "s")} already sent to {client.Email}; you'll find them, with their full history, under My shipments.";
        Send(new NotificationMessage(new NotificationRecipient(client.FullName, client.Email, client.ClientId), "Welcome",
            "Welcome to Snappick", text, ActionUrl: Url("/client/shipments"), ActionLabel: "Open my shipments"));
    }

    private void Send(NotificationMessage m)
    {
        var used = new List<string>();
        foreach (var channel in channels.Where(c => c.CanDeliver(m.To)))
        {
            channel.Deliver(m);
            used.Add(channel.Name);
        }
        logger.LogInformation("Notification {Event} for {Parcel} via {Channels}", m.EventName, m.TrackingNumber ?? "-", used.Count == 0 ? "no channel" : string.Join(", ", used));
    }

    private string? PickupCode(Parcel p) =>
        p.Codes.FirstOrDefault()?.PickupPin ?? db.ParcelCodes.Where(c => c.ParcelId == p.ParcelId).Select(c => c.PickupPin).FirstOrDefault();

    private static string Detail(string? d) => string.IsNullOrWhiteSpace(d) ? "" : $" Note: {d}";
}
