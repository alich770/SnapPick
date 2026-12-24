using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SnapPick.BLL.Pricing;
using SnapPick.BLL.Workflow;
using SnapPick.Common.Dtos;
using SnapPick.Common.Entities;
using SnapPick.Common.Exceptions;
using SnapPick.DAL;

namespace SnapPick.BLL.Services;

// Parcel workflow rules: creation, status changes, drop-off, arrival, pickup verification, expiry and returns.
public partial class ParcelService(
    AppDbContext db, PricingService pricing, CapacityService capacity, NotificationService notify,
    SettingsService settings, ILogger<ParcelService> logger)
{
    // ---------------------------------------------------------------- queries

    public IQueryable<Parcel> WithDetails() => db.Parcels
        .Include(p => p.Sender).Include(p => p.Recipient)
        .Include(p => p.DropoffAgent).Include(p => p.PickupAgent)
        .Include(p => p.ParcelSize).Include(p => p.Service);

    public static ParcelSummaryDto ToSummary(Parcel p) => new(
        p.ParcelId, p.TrackingNumber, p.Status.ToString(),
        p.Sender?.FullName ?? "", p.RecipientName,
        p.DropoffAgent?.PointName ?? "", p.PickupAgent?.PointName ?? "",
        p.ParcelSize?.Name ?? "", p.Service?.DisplayName ?? "", p.WeightKg, p.Price,
        p.CurrentLocation, p.PickupDeadline, p.CreatedAt);

    /// <summary>Finds a parcel from what a scanner or agent typed: tracking number, QR code, or a tracking link.</summary>
    public async Task<Parcel> FindByCode(string raw)
    {
        var code = raw.Trim();
        // A QR label encodes a tracking link like https://host/track/SP12345678?c=SP-abc...; take the parts we know.
        var qr = QrParam().Match(code) is { Success: true } m ? Uri.UnescapeDataString(m.Groups[1].Value) : null;
        var tracking = TrackingInText().Match(code.ToUpperInvariant()) is { Success: true } t ? t.Value : null;

        var parcel = await WithDetails().Include(p => p.Codes)
            .FirstOrDefaultAsync(p => (qr != null && p.Codes.Any(c => c.QrCode == qr))
                                      || p.Codes.Any(c => c.QrCode == code)
                                      || (tracking != null && p.TrackingNumber == tracking));
        return parcel ?? throw new BusinessException("No parcel matches that code.", 404);
    }

    [GeneratedRegex(@"[?&]c=([^&#\s]+)")] private static partial Regex QrParam();
    [GeneratedRegex(@"SP\d{8}")] private static partial Regex TrackingInText();

    // ---------------------------------------------------------------- status changes (state pattern)

    /// <summary>The only place a parcel's status changes: validates the transition, updates location, writes history.</summary>
    public void Transition(Parcel parcel, ParcelStatus next, string locationNote, string? currentLocation = null)
    {
        var state = ParcelStates.For(parcel.Status);
        if (!state.CanMoveTo(next))
            throw new BusinessException($"A parcel that is {Label(parcel.Status)} can't become {Label(next)}.");
        Apply(parcel, next, locationNote, currentLocation);
    }

    // Used by exception resolution to put a parcel back where it was before an incident.
    internal void Restore(Parcel parcel, ParcelStatus previous, string note) => Apply(parcel, previous, note, null);

    private void Apply(Parcel parcel, ParcelStatus next, string locationNote, string? currentLocation)
    {
        logger.LogInformation("Parcel {Tracking}: {From} -> {To}", parcel.TrackingNumber, parcel.Status, next);
        parcel.Status = next;
        parcel.CurrentLocation = currentLocation ?? locationNote;
        db.ParcelStatusHistory.Add(new ParcelStatusHistory { ParcelId = parcel.ParcelId, Status = next, LocationNote = locationNote });
    }

    public static string Label(ParcelStatus s) => Regex.Replace(s.ToString(), "(?<!^)([A-Z])", " $1").ToLowerInvariant();

    // ---------------------------------------------------------------- create / cancel

    public async Task<Parcel> Create(int senderId, CreateParcelRequest req)
    {
        var sender = await db.Clients.FindAsync(senderId) ?? throw new BusinessException("Your account wasn't found.", 401);
        var dropoff = await db.Agents.FindAsync(req.DropoffAgentId) ?? throw new BusinessException("Choose a valid drop-off point.");
        var pickup = await db.Agents.FindAsync(req.PickupAgentId) ?? throw new BusinessException("Choose a valid pickup point.");
        if (dropoff.AgentId == pickup.AgentId) throw new BusinessException("The pickup point must be different from the drop-off point.");
        CapacityService.EnsureSelectable(dropoff, "drop-off point");
        CapacityService.EnsureSelectable(pickup, "pickup point");

        var quote = await pricing.Quote(req.ParcelSizeId, req.ServiceTypeId, req.WeightKg, req.DeclaredValue, req.Insured);
        var email = req.RecipientEmail.Trim().ToLowerInvariant();
        var recipientAccount = await db.Clients.FirstOrDefaultAsync(c => c.Email == email);

        var parcel = new Parcel
        {
            TrackingNumber = await NewTrackingNumber(),
            SenderId = senderId, Sender = sender,
            RecipientName = req.RecipientName.Trim(), RecipientPhone = req.RecipientPhone.Trim(), RecipientEmail = email,
            RecipientId = recipientAccount?.ClientId,
            DropoffAgentId = dropoff.AgentId, DropoffAgent = dropoff,
            PickupAgentId = pickup.AgentId, PickupAgent = pickup,
            ParcelSizeId = req.ParcelSizeId, PricingRuleId = req.ServiceTypeId,
            WeightKg = req.WeightKg, DeclaredValue = req.DeclaredValue, Insured = req.Insured,
            Price = quote.Total,
            Status = ParcelStatus.Created,
            CurrentLocation = "Booked online",
        };
        parcel.History.Add(new ParcelStatusHistory { Status = ParcelStatus.Created, LocationNote = "Shipment created online" });
        parcel.Codes.Add(new ParcelCode { QrCode = $"SP-{Guid.NewGuid():N}", PickupPin = await NewPickupPin() });
        db.Parcels.Add(parcel);

        // The label (with its QR code) is produced right away, so the shipment moves straight to Label Generated.
        parcel.Status = ParcelStatus.LabelGenerated;
        parcel.CurrentLocation = $"Waiting to be dropped off at {dropoff.PointName}";
        parcel.History.Add(new ParcelStatusHistory { Status = ParcelStatus.LabelGenerated, LocationNote = "Shipping label and QR code generated" });

        db.Payments.Add(new Payment
        {
            Parcel = parcel, ClientId = senderId, Amount = parcel.Price, Method = req.PaymentMethod,
            PaymentStatus = req.PaymentMethod == PaymentMethod.Cash ? PaymentStatus.Pending : PaymentStatus.Paid
        });
        await db.SaveChangesAsync();

        // Notifications reference the parcel, so they're written once it has its id.
        notify.Notify(parcel, NotificationEvent.ShipmentCreated);
        await db.SaveChangesAsync();
        logger.LogInformation("Parcel {Tracking} created by client {ClientId} ({Service}, {Price})", parcel.TrackingNumber, senderId, quote.ServiceName, parcel.Price);
        return parcel;
    }

    public async Task Cancel(Parcel parcel)
    {
        if (!ParcelStates.For(parcel.Status).CanCancel)
            throw new BusinessException("This shipment can't be cancelled anymore. It has already been dropped off.");
        Transition(parcel, ParcelStatus.Cancelled, "Cancelled by sender");
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.ParcelId == parcel.ParcelId);
        if (payment is { PaymentStatus: PaymentStatus.Paid }) payment.PaymentStatus = PaymentStatus.Refunded;
        if (payment is { PaymentStatus: PaymentStatus.Pending }) payment.PaymentStatus = PaymentStatus.Failed;
        notify.Notify(parcel, NotificationEvent.Cancelled);
        await db.SaveChangesAsync();
    }

    // ---------------------------------------------------------------- pickup point workflows

    /// <summary>Drop-off (section 3.8): the agent validates the shipment, it becomes Dropped Off, capacity goes up.</summary>
    public async Task ReceiveDropoff(Parcel parcel, int agentId)
    {
        if (parcel.DropoffAgentId != agentId)
            throw new BusinessException($"This parcel was booked for drop-off at {parcel.DropoffAgent?.PointName}, not here.");
        if (parcel.Status is ParcelStatus.Created) Transition(parcel, ParcelStatus.LabelGenerated, "Shipping label generated");
        await capacity.Arrive(parcel, agentId);
        Transition(parcel, ParcelStatus.DroppedOff, $"Dropped off at {parcel.DropoffAgent!.PointName}");
        var payment = await db.Payments.FirstOrDefaultAsync(p => p.ParcelId == parcel.ParcelId);
        if (payment is { Method: PaymentMethod.Cash, PaymentStatus: PaymentStatus.Pending })
            payment.PaymentStatus = PaymentStatus.Paid;
        notify.Notify(parcel, NotificationEvent.DroppedOff);
        await db.SaveChangesAsync();
    }

    /// <summary>The agent receives the parcel from the driver and shelves it: Ready For Pickup, deadline starts.</summary>
    public async Task ReceiveFromDriver(Parcel parcel, int agentId)
    {
        if (parcel.PickupAgentId != agentId)
            throw new BusinessException("This parcel isn't addressed to your pickup point. Report it as a wrong-point exception.");
        if (parcel.Status != ParcelStatus.ArrivedAtPickupPoint)
            throw new BusinessException($"Only parcels that have arrived from a driver can be shelved. This one is {Label(parcel.Status)}.");

        var point = parcel.PickupAgent!;
        parcel.PickupDeadline = DateTime.UtcNow.AddDays(await settings.PickupDays(point.PointType));
        parcel.PickupReminderSent = false;
        var code = await db.ParcelCodes.FirstAsync(c => c.ParcelId == parcel.ParcelId);
        code.ExpiresAt = parcel.PickupDeadline;

        Transition(parcel, ParcelStatus.ReadyForPickup, $"On the shelf at {point.PointName}", $"Ready for pickup at {point.PointName}");
        notify.Notify(parcel, NotificationEvent.ReadyForPickup);
        await db.SaveChangesAsync();
    }

    /// <summary>Recipient pickup (section 3.10): code verified, proof recorded, status Picked Up, capacity goes down.</summary>
    public async Task<ProofOfDelivery> ConfirmPickup(Parcel parcel, int agentId, string pin, string recipientName, string notes)
    {
        if (parcel.PickupAgentId != agentId)
            throw new BusinessException("This parcel isn't at your pickup point.");
        if (!ParcelStates.For(parcel.Status).CanBePickedUp)
            throw new BusinessException($"This parcel can't be collected yet. It is {Label(parcel.Status)}.");

        var code = await db.ParcelCodes.FirstAsync(c => c.ParcelId == parcel.ParcelId);
        if (code.IsUsed) throw new BusinessException("This parcel has already been collected.");
        if (!CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(code.PickupPin), System.Text.Encoding.UTF8.GetBytes(pin.Trim())))
        {
            logger.LogWarning("Wrong pickup code for parcel {Tracking} at agent {AgentId}", parcel.TrackingNumber, agentId);
            throw new BusinessException("Wrong pickup code. Check the code in the recipient's notification.");
        }

        Transition(parcel, ParcelStatus.PickedUp, $"Collected by {recipientName.Trim()} at {parcel.PickupAgent!.PointName}");
        code.IsUsed = true;
        await capacity.Leave(parcel);
        var proof = new ProofOfDelivery
        {
            ParcelId = parcel.ParcelId, AgentId = agentId, ProofType = ProofType.PinCode,
            ProofUrl = $"pickup-code-verified:{parcel.TrackingNumber}", PickupCode = code.PickupPin,
            RecipientName = recipientName.Trim(), Notes = notes.Trim(), ConfirmedAt = DateTime.UtcNow
        };
        db.ProofOfDelivery.Add(proof);
        notify.Notify(parcel, NotificationEvent.Collected);
        await db.SaveChangesAsync();
        return proof;
    }

    // ---------------------------------------------------------------- expiry, reminders, returns (section 3.11)

    /// <summary>Background job step: remind recipients before the deadline, expire overdue parcels and start their return.</summary>
    public async Task<(int Reminded, int Expired)> RunPickupDeadlines()
    {
        var now = DateTime.UtcNow;
        var reminderDays = await settings.GetInt(SettingsService.ReminderDaysBeforeExpiry);

        var dueForReminder = await WithDetails()
            .Where(p => p.Status == ParcelStatus.ReadyForPickup && !p.PickupReminderSent
                        && p.PickupDeadline > now && p.PickupDeadline <= now.AddDays(reminderDays))
            .ToListAsync();
        foreach (var p in dueForReminder)
        {
            notify.Notify(p, NotificationEvent.PickupReminder);
            p.PickupReminderSent = true;
        }

        var overdue = await WithDetails()
            .Where(p => p.Status == ParcelStatus.ReadyForPickup && p.PickupDeadline < now)
            .ToListAsync();
        foreach (var p in overdue)
        {
            Transition(p, ParcelStatus.PickupExpired, "Pickup deadline passed", $"Expired at {p.PickupAgent!.PointName}");
            db.ParcelExceptions.Add(new ParcelException
            {
                ParcelId = p.ParcelId, ExceptionType = ExceptionType.RecipientDidNotCollect,
                Description = $"Not collected before {p.PickupDeadline:dd MMM yyyy}. Returned to sender automatically.",
                Status = ExceptionStatus.Resolved, Resolution = ExceptionResolution.ReturnToSender,
                ResolvedBy = "System", ResolvedAt = now, ResolutionNotes = "Automatic return after pickup expiry"
            });
            StartReturn(p, "Not collected before the pickup deadline");
            notify.Notify(p, NotificationEvent.PickupExpired);
        }

        if (dueForReminder.Count + overdue.Count > 0) await db.SaveChangesAsync();
        return (dueForReminder.Count, overdue.Count);
    }

    /// <summary>Opens the return-to-sender workflow: status, location, and a return request for the operations team.</summary>
    public void StartReturn(Parcel parcel, string reason)
    {
        Transition(parcel, ParcelStatus.ReturnToSenderInitiated, $"Return to sender started: {reason}",
            $"Waiting for return at {parcel.PickupAgent?.PointName ?? "the network"}");
        db.ReturnRequests.Add(new ReturnRequest { ParcelId = parcel.ParcelId, Reason = reason, ReturnStatus = ReturnStatus.Requested });
    }

    // ---------------------------------------------------------------- helpers

    private async Task<string> NewTrackingNumber()
    {
        while (true)
        {
            var candidate = $"SP{RandomNumberGenerator.GetInt32(10000000, 100000000)}";
            if (!await db.Parcels.AnyAsync(p => p.TrackingNumber == candidate)) return candidate;
        }
    }

    // Business rule: pickup codes are unique among parcels that haven't been collected (also enforced by a DB index).
    private async Task<string> NewPickupPin()
    {
        while (true)
        {
            var pin = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
            if (!await db.ParcelCodes.AnyAsync(c => c.PickupPin == pin && !c.IsUsed)) return pin;
        }
    }
}
