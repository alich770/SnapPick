namespace SnapPick.Common.Entities;

// Audit fields on every main table (document: "Data Model and Audit").
// CreatedBy / UpdatedBy hold the acting user as "Role#Id" (e.g. "Agent#3"), or null for system jobs.
public abstract class AuditableEntity
{
    public string? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
}

// Accounts that can log in. Non-client accounts need admin approval before they can log in.
public interface IAccount
{
    string Email { get; set; }
    string PasswordHash { get; set; }
    bool IsApproved { get; set; }
}

// Staff accounts: system administrators and operations managers (Role decides which).
public class Admin : AuditableEntity, IAccount
{
    public int AdminId { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public AdminRole Role { get; set; } = AdminRole.Admin;
    public bool IsApproved { get; set; }
}

// Customer / sender. Also linked as recipient when a shipment's recipient email matches.
public class Client : AuditableEntity, IAccount
{
    public int ClientId { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool IsApproved { get; set; } = true;
}

// A pickup point (partner shop, branch, or locker), operated by an agent account.
public class Agent : AuditableEntity, IAccount
{
    public int AgentId { get; set; }
    public string PointName { get; set; } = "";
    public PointType PointType { get; set; }
    public string Address { get; set; } = "";
    public string City { get; set; } = "";
    public string ContactPerson { get; set; } = "";
    public string Phone { get; set; } = "";
    public string OpeningHours { get; set; } = "";
    public int MaxCapacity { get; set; }
    // Parcels physically at this point right now. Goes up when a parcel arrives, down when it leaves.
    public int CurrentLoad { get; set; }
    // Inactive points can't be selected for new shipments (managed by admins / operations managers).
    public bool IsActive { get; set; } = true;
    // Map position (WGS84). Shown on pickup-point and tracking maps.
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool IsApproved { get; set; }
}

public class SortingCenter : AuditableEntity, IAccount
{
    public int SortingCenterId { get; set; }
    public string CenterName { get; set; } = "";
    public string City { get; set; } = "";
    public string Address { get; set; } = "";
    public int DailyCapacity { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool IsApproved { get; set; }
}

public class Driver : AuditableEntity, IAccount
{
    public int DriverId { get; set; }
    public string FullName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string LicenseNumber { get; set; } = "";
    public string VehiclePlate { get; set; } = "";
    public int SortingCenterId { get; set; }
    public SortingCenter? SortingCenter { get; set; }
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool IsApproved { get; set; }
}

// Parcel sizes S / M / L / XL with their weight limit and base price.
public class ParcelSize : AuditableEntity
{
    public int ParcelSizeId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string SizeLabel { get; set; } = "";
    public decimal MaxWeightKg { get; set; }
    public decimal BasePrice { get; set; }
    // Inactive sizes can't be chosen for new shipments (sizes used by shipments are switched off, not deleted).
    public bool IsActive { get; set; } = true;
}

// A service type customers can book (Standard, Express, ...), created and edited by admins.
// PricingModel picks the pricing strategy; the numbers below are its settings.
public class PricingRule : AuditableEntity
{
    public int PricingRuleId { get; set; }
    // Short code printed on the shipping label (STD, EXP, ...). Unique.
    public string Code { get; set; } = "";
    public PricingModel PricingModel { get; set; }
    public string DisplayName { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal PriceMultiplier { get; set; } = 1m;
    public decimal PerKgRate { get; set; }
    public decimal InsuranceRatePercent { get; set; }
    public decimal MinInsuranceFee { get; set; }
    public int DeliveryDays { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Parcel : AuditableEntity
{
    public int ParcelId { get; set; }
    public string TrackingNumber { get; set; } = "";
    public int SenderId { get; set; }
    public Client? Sender { get; set; }
    // Recipient details are stored on the shipment; the recipient doesn't need an account.
    public string RecipientName { get; set; } = "";
    public string RecipientPhone { get; set; } = "";
    public string RecipientEmail { get; set; } = "";
    // Linked when a client account uses the recipient email (they then see the parcel and PIN in the portal).
    public int? RecipientId { get; set; }
    public Client? Recipient { get; set; }
    public int DropoffAgentId { get; set; }
    public Agent? DropoffAgent { get; set; }
    public int PickupAgentId { get; set; }
    public Agent? PickupAgent { get; set; }
    public int ParcelSizeId { get; set; }
    public ParcelSize? ParcelSize { get; set; }
    public int PricingRuleId { get; set; }
    public PricingRule? Service { get; set; }
    public decimal WeightKg { get; set; }
    public decimal? DeclaredValue { get; set; }
    public bool Insured { get; set; }
    public decimal Price { get; set; }
    public ParcelStatus Status { get; set; }
    // Human-readable "where is it now", updated with every status change.
    public string CurrentLocation { get; set; } = "";
    // The pickup point physically holding the parcel (drop-off or destination), for capacity bookkeeping.
    public int? HeldAtAgentId { get; set; }
    public DateTime? PickupDeadline { get; set; }
    public bool PickupReminderSent { get; set; }

    public List<ParcelStatusHistory> History { get; set; } = [];
    public List<ParcelCode> Codes { get; set; } = [];
}

public class ParcelStatusHistory
{
    public int HistoryId { get; set; }
    public int ParcelId { get; set; }
    public ParcelStatus Status { get; set; }
    public string LocationNote { get; set; } = "";
    public string? ChangedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

// Shipment label code (QR) and the recipient's pickup code (PIN). Unused PINs are unique.
public class ParcelCode : AuditableEntity
{
    public int CodeId { get; set; }
    public int ParcelId { get; set; }
    public string QrCode { get; set; } = "";
    public string PickupPin { get; set; } = "";
    public bool IsUsed { get; set; }
    public DateTime? ExpiresAt { get; set; }
}

// Parcel movement (document: ParcelMovement) carried out by a driver.
public class Transfer : AuditableEntity
{
    public int TransferId { get; set; }
    public int ParcelId { get; set; }
    public Parcel? Parcel { get; set; }
    public int SortingCenterId { get; set; }
    public SortingCenter? SortingCenter { get; set; }
    // Destination hub for hub-to-hub transfers.
    public int? ToSortingCenterId { get; set; }
    public SortingCenter? ToSortingCenter { get; set; }
    public int DriverId { get; set; }
    public Driver? Driver { get; set; }
    public TaskType TaskType { get; set; }
    public TransferTaskStatus TaskStatus { get; set; }
    public DateTime ScheduledAt { get; set; }
    public DateTime? PickedUpAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public ParcelCondition Condition { get; set; } = ParcelCondition.Good;
    public string Notes { get; set; } = "";
}

// Proof of delivery to a pickup point, and proof of pickup by the recipient (document: PickupProof).
public class ProofOfDelivery : AuditableEntity
{
    public int PodId { get; set; }
    public int ParcelId { get; set; }
    public int? DriverId { get; set; }
    public int AgentId { get; set; }
    public ProofType ProofType { get; set; }
    public string ProofUrl { get; set; } = "";
    public string RecipientName { get; set; } = "";
    public string PickupCode { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateTime ConfirmedAt { get; set; }
}

public class ReturnRequest : AuditableEntity
{
    public int ReturnId { get; set; }
    public int ParcelId { get; set; }
    public Parcel? Parcel { get; set; }
    public string Reason { get; set; } = "";
    public ReturnStatus ReturnStatus { get; set; }
    public DateTime? ReturnedAt { get; set; }
}

// Damaged, lost, wrong point, not collected, point full, driver delay (section 3.13).
public class ParcelException : AuditableEntity
{
    public int ExceptionId { get; set; }
    public int ParcelId { get; set; }
    public Parcel? Parcel { get; set; }
    public ExceptionType ExceptionType { get; set; }
    public string Description { get; set; } = "";
    public ExceptionStatus Status { get; set; } = ExceptionStatus.Open;
    // Parcel status before a Damaged/Lost report, so "resume" can put it back.
    public ParcelStatus? PreviousStatus { get; set; }
    public ExceptionResolution? Resolution { get; set; }
    public string? ResolvedBy { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public string ResolutionNotes { get; set; } = "";
}

public class Payment : AuditableEntity
{
    public int PaymentId { get; set; }
    public int ParcelId { get; set; }
    public Parcel? Parcel { get; set; }
    public int ClientId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentStatus PaymentStatus { get; set; }
}

public class Notification : AuditableEntity
{
    public int NotificationId { get; set; }
    public int ClientId { get; set; }
    public int? ParcelId { get; set; }
    public string Message { get; set; } = "";
    public bool IsRead { get; set; }
    public DateTime SentAt { get; set; }
}

// Email outbox: messages are stored with the change that caused them and sent by a background job,
// so a slow or unavailable mail server never blocks or breaks a shipment.
public class EmailMessage
{
    public int EmailMessageId { get; set; }
    public string ToAddress { get; set; } = "";
    public string ToName { get; set; } = "";
    public string Subject { get; set; } = "";
    public string HtmlBody { get; set; } = "";
    public string TextBody { get; set; } = "";
    public int? ParcelId { get; set; }
    public string EventName { get; set; } = "";
    public EmailStatus Status { get; set; } = EmailStatus.Pending;
    public int Attempts { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public DateTime? SentAt { get; set; }
    public string? LastError { get; set; }
}

// Editable system settings (pickup days, reminder timing, ...). Managed by admins.
public class SystemSetting : AuditableEntity
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public string Description { get; set; } = "";
}

// Audit trail of important changes by any user (shipments, status, movements, pickups,
// exceptions, pricing, capacity) and of every admin change.
public class AuditLog
{
    public int LogId { get; set; }
    public int? AdminId { get; set; }
    public Admin? Admin { get; set; }
    public string ActorRole { get; set; } = "";
    public int? ActorId { get; set; }
    public string ActorName { get; set; } = "";
    public string TableName { get; set; } = "";
    public string RecordId { get; set; } = "";
    public AuditAction Action { get; set; }
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
    public DateTime CreatedAt { get; set; }
}
