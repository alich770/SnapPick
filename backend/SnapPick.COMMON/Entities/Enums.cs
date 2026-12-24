namespace SnapPick.Common.Entities;

// Admins table holds staff accounts: system administrators and operations managers.
public enum AdminRole { SuperAdmin, Admin, OperationsManager }

public enum PointType { Shop, Locker, Branch }

// Full parcel lifecycle from the project document (section 3.5).
public enum ParcelStatus
{
    Created,
    LabelGenerated,
    DroppedOff,
    CollectedByDriver,
    InTransit,
    AtSortingHub,
    OutForDelivery,
    ArrivedAtPickupPoint,
    ReadyForPickup,
    PickedUp,
    PickupExpired,
    ReturnToSenderInitiated,
    ReturnedToSender,
    Cancelled,
    Lost,
    Damaged
}

// How a service type's price is calculated: one pricing strategy per model (strategy pattern).
// Admins create service types (Standard, Express, ...) and pick the model each one uses.
public enum PricingModel { Standard, Express, Economy, ReturnShipment }

public enum PaymentMethod { Cash, Card, Wallet }

public enum PaymentStatus { Pending, Paid, Refunded, Failed }

// Movement types: drop-off point → hub, hub → hub, hub → pickup point, pickup point → sender.
public enum TaskType { Collection, HubTransfer, Delivery, Return }

public enum TransferTaskStatus { Scheduled, InProgress, Completed, Failed }

public enum ParcelCondition { Good, Damaged }

public enum ProofType { QrScan, PinCode, Signature, Photo }

public enum ReturnStatus { Requested, InTransit, Returned, Cancelled }

// Exception types from section 3.13.
public enum ExceptionType { Damaged, Lost, WrongPickupPoint, RecipientDidNotCollect, PickupPointFull, DriverDelay }

public enum ExceptionStatus { Open, Resolved }

// How an operations manager closed an exception.
public enum ExceptionResolution { Resumed, ReturnToSender, ClosedAsLost, NoActionNeeded }

public enum EmailStatus { Pending, Sent, Failed }

public enum AuditAction { Create, Update, Delete }

public static class Roles
{
    public const string Admin = "Admin";
    public const string OperationsManager = "OperationsManager";
    public const string Client = "Client";
    public const string Driver = "Driver";
    public const string Agent = "Agent";
    public const string SortingCenter = "SortingCenter";

    public static readonly string[] All = [Admin, OperationsManager, Client, Driver, Agent, SortingCenter];

    // Staff who oversee the whole network.
    public const string Management = Admin + "," + OperationsManager;
}
