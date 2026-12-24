using System.ComponentModel.DataAnnotations;
using SnapPick.Common.Entities;

namespace SnapPick.Common.Dtos;

// ---------- Auth ----------
// Role is optional: without it the account type is found from the email (public log-in page).
// The staff log-in page sends Role = Admin so staff accounts are never reached from the public page.
public record LoginRequest([Required, EmailAddress] string Email, [Required] string Password, string? Role = null);

// Returned (409) when one email has several account types with the same password; the client asks which one.
public record AccountChoice(string Role, string Name);

public record AuthResponse(string Token, int Id, string Role, string Name, string Email);

public record SignupResult(string Message, bool RequiresApproval, AuthResponse? Auth);

public record ClientSignup(
    [Required, StringLength(120)] string FullName, [Required, EmailAddress] string Email, [Required, StringLength(40)] string Phone,
    [Required, MinLength(8)] string Password);

public record AgentSignup(
    [Required, StringLength(120)] string PointName, [Required] PointType PointType, [Required, StringLength(200)] string Address,
    [Required, StringLength(80)] string City, [Range(1, 10000)] int MaxCapacity,
    [Required, EmailAddress] string Email, [Required, MinLength(8)] string Password,
    [StringLength(120)] string ContactPerson = "", [StringLength(40)] string Phone = "", [StringLength(200)] string OpeningHours = "",
    [Range(-90, 90)] double? Latitude = null, [Range(-180, 180)] double? Longitude = null);

public record DriverSignup(
    [Required, StringLength(120)] string FullName, [Required, StringLength(40)] string Phone, [Required, StringLength(40)] string LicenseNumber,
    [Required, StringLength(20)] string VehiclePlate, [Range(1, int.MaxValue)] int SortingCenterId,
    [Required, EmailAddress] string Email, [Required, MinLength(8)] string Password);

public record SortingCenterSignup(
    [Required, StringLength(120)] string CenterName, [Required, StringLength(80)] string City, [Required, StringLength(200)] string Address,
    [Range(1, 1000000)] int DailyCapacity, [Required, EmailAddress] string Email, [Required, MinLength(8)] string Password,
    [Range(-90, 90)] double? Latitude = null, [Range(-180, 180)] double? Longitude = null);

// Admins create staff accounts: another admin or an operations manager.
public record CreateStaffRequest([Required, StringLength(120)] string FullName, [Required, EmailAddress] string Email,
    [Required, MinLength(8)] string Password, AdminRole Role = AdminRole.Admin);

// ---------- Reference data ----------
// UsedBy = number of shipments booked with it (used sizes and services can be switched off but not deleted).
public record ParcelSizeDto(int ParcelSizeId, string Code, string Name, string SizeLabel, decimal MaxWeightKg, decimal BasePrice,
    bool IsActive = true, int UsedBy = 0);

public record ParcelSizeRequest([Required, StringLength(4)] string Code, [Required, StringLength(40)] string Name, [Required, StringLength(80)] string SizeLabel,
    [Range(0.1, 1000)] decimal MaxWeightKg, [Range(0, 100000)] decimal BasePrice, bool IsActive = true);

// A service type. PricingModel = the pricing strategy it uses (Standard, Express, Economy, ReturnShipment).
public record PricingRuleDto(int PricingRuleId, string Code, string PricingModel, string DisplayName, string Description, decimal PriceMultiplier,
    decimal PerKgRate, decimal InsuranceRatePercent, decimal MinInsuranceFee, int DeliveryDays, bool IsActive, int UsedBy = 0);

public record PricingRuleRequest([Required, RegularExpression("^[A-Za-z0-9]{2,6}$", ErrorMessage = "Use a 2 to 6 letter code, like EXP.")] string Code,
    PricingModel PricingModel, [Required, StringLength(40)] string DisplayName, [StringLength(200)] string Description,
    [Range(0.1, 10)] decimal PriceMultiplier, [Range(0, 1000)] decimal PerKgRate, [Range(0, 100)] decimal InsuranceRatePercent,
    [Range(0, 10000)] decimal MinInsuranceFee, [Range(0, 60)] int DeliveryDays, bool IsActive);

public record PriceQuoteRequest([Range(1, int.MaxValue)] int ParcelSizeId, [Range(1, int.MaxValue)] int ServiceTypeId, [Range(0.01, 1000)] decimal WeightKg,
    [Range(0, 1000000)] decimal? DeclaredValue, bool Insured);

public record PriceQuoteDto(string ServiceType, string ServiceName, decimal BasePrice, decimal WeightCharge, decimal ServiceAdjustment,
    decimal Insurance, decimal Total, int DeliveryDays);

public record PickupPointDto(int AgentId, string PointName, string PointType, string Address, string City, int MaxCapacity, int CurrentLoad,
    double? Latitude, double? Longitude, string ContactPerson, string Phone, string OpeningHours, bool IsActive);

public record PickupPointUpdate([Required, StringLength(120)] string PointName, PointType PointType, [Required, StringLength(200)] string Address,
    [Required, StringLength(80)] string City, [StringLength(120)] string ContactPerson, [StringLength(40)] string Phone,
    [StringLength(200)] string OpeningHours, [Range(1, 10000)] int MaxCapacity, bool IsActive,
    [Range(-90, 90)] double? Latitude, [Range(-180, 180)] double? Longitude);

public record SortingCenterDto(int SortingCenterId, string CenterName, string City, string Address, int DailyCapacity, double? Latitude, double? Longitude);

public record SettingDto(string Key, string Value, string Description);

public record SettingUpdate([Required, StringLength(200)] string Value);

// ---------- Parcels ----------
public record CreateParcelRequest(
    [Required, StringLength(120)] string RecipientName,
    [Required, StringLength(40)] string RecipientPhone,
    [Required, EmailAddress] string RecipientEmail,
    [Range(1, int.MaxValue)] int DropoffAgentId,
    [Range(1, int.MaxValue)] int PickupAgentId,
    [Range(1, int.MaxValue)] int ParcelSizeId,
    [Range(1, int.MaxValue)] int ServiceTypeId,
    [Range(0.01, 1000)] decimal WeightKg,
    [Range(0, 1000000)] decimal? DeclaredValue,
    bool Insured,
    PaymentMethod PaymentMethod);

public record ParcelSummaryDto(
    int ParcelId, string TrackingNumber, string Status, string SenderName, string RecipientName,
    string DropoffPoint, string PickupPoint, string ParcelSize, string ServiceType, decimal WeightKg, decimal Price,
    string CurrentLocation, DateTime? PickupDeadline, DateTime CreatedAt);

public record StatusHistoryDto(string Status, string LocationNote, DateTime At);

public record ParcelDetailDto(
    ParcelSummaryDto Parcel, List<StatusHistoryDto> History,
    string? QrCode, string? PickupPin, string? PaymentStatus, JourneyDto Journey,
    string RecipientPhone, string RecipientEmail, decimal? DeclaredValue, bool Insured,
    bool CanCancel, bool HasPickupProof, bool HasReturnReport, List<ExceptionDto> Exceptions);

public record TrackingDto(string TrackingNumber, string Status, string CurrentLocation, string PickupPoint, string PickupAddress,
    DateTime? PickupDeadline, List<StatusHistoryDto> History, JourneyDto Journey);

// ---------- Map journey ----------
// Kind = DropOff | SortingCenter | PickupPoint. Coordinates are null when a point has no location yet.
public record JourneyStopDto(string Kind, string Name, string Address, double? Latitude, double? Longitude, bool Reached);

// Where the parcel is now: at a stop, or between two stops while a driver carries it.
public record JourneyPositionDto(double Latitude, double Longitude, string Label, bool Moving);

public record JourneyDto(List<JourneyStopDto> Stops, JourneyPositionDto? Current);

// ---------- Pickup point operations ----------
// Code = tracking number, the label's QR code, or a tracking link containing either.
public record ScanRequest([Required, StringLength(300)] string Code);

// What the counter screen should offer after a scan: ReceiveDropoff, ReceiveFromDriver, ConfirmPickup, or None.
public record ScanResultDto(ParcelSummaryDto Parcel, string NextAction, string Message);

public record PickupConfirmRequest([Required, StringLength(300)] string Code, [Required, StringLength(12)] string Pin,
    [Required, StringLength(120)] string RecipientName, [StringLength(500)] string Notes = "");

// ---------- Transfers (parcel movements) ----------
public record CreateTransferRequest([Range(1, int.MaxValue)] int ParcelId, [Range(1, int.MaxValue)] int DriverId, TaskType TaskType,
    DateTime? ScheduledAt, int? ToSortingCenterId = null);

public record TransferDto(
    int TransferId, int ParcelId, string TrackingNumber, string TaskType, string TaskStatus,
    string DriverName, string From, string To, DateTime ScheduledAt, DateTime? PickedUpAt, DateTime? DeliveredAt,
    string Condition, string Notes);

public record CompleteTransferRequest(ParcelCondition Condition = ParcelCondition.Good, [StringLength(500)] string Notes = "");

public record FailTransferRequest([Required, StringLength(500)] string Reason);

// ---------- Exceptions ----------
public record ReportExceptionRequest([Required, StringLength(300)] string Code, ExceptionType Type, [Required, StringLength(1000)] string Description);

public record ResolveExceptionRequest(ExceptionResolution Resolution, [Required, StringLength(1000)] string Notes);

public record ExceptionDto(int ExceptionId, int ParcelId, string TrackingNumber, string Type, string Description, string Status,
    string ReportedBy, DateTime ReportedAt, string? Resolution, string? ResolvedBy, DateTime? ResolvedAt, string ResolutionNotes,
    string ParcelStatus);

// ---------- Other ----------
public record NotificationDto(int NotificationId, int? ParcelId, string Message, bool IsRead, DateTime SentAt);

public record PaymentDto(int PaymentId, int ParcelId, string TrackingNumber, decimal Amount, string Method, string PaymentStatus, DateTime CreatedAt);

public record MetricDto(string Label, string Value);

public record DashboardDto(string Title, string Subtitle, List<MetricDto> Metrics);

public record AccountDto(string Role, int Id, string Name, string Email, DateTime CreatedAt, bool Approved);

public record AuditLogDto(int LogId, string ActorRole, string ActorName, string TableName, string RecordId, string Action,
    string? OldValues, string? NewValues, DateTime CreatedAt);

public record DriverDto(int DriverId, string FullName, string Phone, string VehiclePlate, int SortingCenterId, string HubName = "");

public record ReturnDto(int ReturnId, int ParcelId, string TrackingNumber, string Reason, string ReturnStatus, string ParcelStatus,
    string SenderName, string ReturnTo, DateTime CreatedAt, DateTime? ReturnedAt);

// ---------- Reports ----------
// A generic table so every report renders and exports the same way.
public record ReportDto(string Key, string Title, string Description, List<string> Columns, List<List<string>> Rows, List<MetricDto> Totals);

public record ReportInfoDto(string Key, string Title, string Description);
