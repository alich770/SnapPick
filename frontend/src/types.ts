export type Role = 'Client' | 'Agent' | 'Driver' | 'SortingCenter' | 'Admin' | 'OperationsManager'

export const ROLE_LABELS: Record<Role, string> = {
  Client: 'Client',
  Agent: 'Pickup point',
  Driver: 'Driver',
  SortingCenter: 'Sorting center',
  Admin: 'Admin',
  OperationsManager: 'Operations manager',
}

export interface AuthUser {
  token: string
  id: number
  role: Role
  name: string
  email: string
}

export interface ParcelSummary {
  parcelId: number
  trackingNumber: string
  status: string
  senderName: string
  recipientName: string
  dropoffPoint: string
  pickupPoint: string
  parcelSize: string
  serviceType: string
  weightKg: number
  price: number
  currentLocation: string
  pickupDeadline: string | null
  createdAt: string
}

export interface StatusHistory {
  status: string
  locationNote: string
  at: string
}

export interface ParcelDetail {
  parcel: ParcelSummary
  history: StatusHistory[]
  qrCode: string | null
  pickupPin: string | null
  paymentStatus: string | null
  journey: Journey
  recipientPhone: string
  recipientEmail: string
  declaredValue: number | null
  insured: boolean
  canCancel: boolean
  hasPickupProof: boolean
  hasReturnReport: boolean
  exceptions: ParcelExceptionItem[]
}

export interface JourneyStop {
  kind: 'DropOff' | 'SortingCenter' | 'PickupPoint'
  name: string
  address: string
  latitude: number | null
  longitude: number | null
  reached: boolean
}

export interface Journey {
  stops: JourneyStop[]
  current: { latitude: number; longitude: number; label: string; moving: boolean } | null
}

export interface ParcelExceptionItem {
  exceptionId: number
  parcelId: number
  trackingNumber: string
  type: string
  description: string
  status: string
  reportedBy: string
  reportedAt: string
  resolution: string | null
  resolvedBy: string | null
  resolvedAt: string | null
  resolutionNotes: string
  parcelStatus: string
}

export interface Tracking {
  trackingNumber: string
  status: string
  currentLocation: string
  pickupPoint: string
  pickupAddress: string
  pickupDeadline: string | null
  history: StatusHistory[]
  journey: Journey
}

export interface PickupPoint {
  agentId: number
  pointName: string
  pointType: string
  address: string
  city: string
  maxCapacity: number
  currentLoad: number
  latitude: number | null
  longitude: number | null
  contactPerson: string
  phone: string
  openingHours: string
  isActive: boolean
}

export interface ParcelSize {
  parcelSizeId: number
  code: string
  name: string
  sizeLabel: string
  maxWeightKg: number
  basePrice: number
  isActive: boolean
  usedBy: number
}

// The pricing strategy a service type uses.
export type PricingModelName = 'Standard' | 'Express' | 'Economy' | 'ReturnShipment'

// A service type customers can book (set up by admins).
export interface PricingRule {
  pricingRuleId: number
  code: string
  pricingModel: PricingModelName
  displayName: string
  description: string
  priceMultiplier: number
  perKgRate: number
  insuranceRatePercent: number
  minInsuranceFee: number
  deliveryDays: number
  isActive: boolean
  usedBy: number
}

export interface PriceQuote {
  serviceType: string
  serviceName: string
  basePrice: number
  weightCharge: number
  serviceAdjustment: number
  insurance: number
  total: number
  deliveryDays: number
}

export interface ScanResult {
  parcel: ParcelSummary
  nextAction: 'ReceiveDropoff' | 'ReceiveFromDriver' | 'ConfirmPickup' | 'None'
  message: string
}

export interface ReturnItem {
  returnId: number
  parcelId: number
  trackingNumber: string
  reason: string
  returnStatus: string
  parcelStatus: string
  senderName: string
  returnTo: string
  createdAt: string
  returnedAt: string | null
}

export interface Setting {
  key: string
  value: string
  description: string
}

export interface ReportInfo {
  key: string
  title: string
  description: string
}

export interface Report extends ReportInfo {
  columns: string[]
  rows: string[][]
  totals: { label: string; value: string }[]
}

export interface SortingCenter {
  sortingCenterId: number
  centerName: string
  city: string
  address: string
  latitude: number | null
  longitude: number | null
}

export interface Transfer {
  transferId: number
  parcelId: number
  trackingNumber: string
  taskType: string
  taskStatus: string
  driverName: string
  from: string
  to: string
  scheduledAt: string
  pickedUpAt: string | null
  deliveredAt: string | null
  condition: string
  notes: string
}

export interface Dashboard {
  title: string
  subtitle: string
  metrics: { label: string; value: string }[]
}

export interface NotificationItem {
  notificationId: number
  parcelId: number | null
  message: string
  isRead: boolean
  sentAt: string
}

export interface Payment {
  paymentId: number
  parcelId: number
  trackingNumber: string
  amount: number
  method: string
  paymentStatus: string
  createdAt: string
}

export interface Account {
  role: Role
  id: number
  name: string
  email: string
  createdAt: string
  approved: boolean
}

export interface AuditLog {
  logId: number
  actorRole: string
  actorName: string
  tableName: string
  recordId: string
  action: string
  oldValues: string | null
  newValues: string | null
  createdAt: string
}

export interface Driver {
  driverId: number
  fullName: string
  phone: string
  vehiclePlate: string
  sortingCenterId: number
  hubName: string
}
