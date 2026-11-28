// Mirrors the C# DTOs in src/Services/*/Endpoints. Enums are serialized as strings.

export const SHIPMENT_STATUSES = ['Pending', 'PickedUp', 'InTransit', 'OutForDelivery', 'Delivered', 'Cancelled'] as const
export type ShipmentStatus = (typeof SHIPMENT_STATUSES)[number]

export const SERVICE_LEVELS = ['Standard', 'Express', 'Overnight'] as const
export type ServiceLevel = (typeof SERVICE_LEVELS)[number]

export interface UserProfile {
  id: string
  email: string
  displayName: string
  roles: string[]
}

export interface TokenResponse {
  accessToken: string
  expiresAt: string
  refreshToken: string
  user: UserProfile
}

export interface Address {
  line1: string
  city: string
  postalCode: string
  country: string
}

export interface OrderItem {
  description: string
  quantity: number
  weightKg: number
}

export interface OrderSummary {
  id: string
  trackingNumber: string
  customerName: string
  originCity: string
  destinationCity: string
  serviceLevel: ServiceLevel
  status: ShipmentStatus
  price: number
  createdAt: string
}

export interface StatusChange {
  status: ShipmentStatus
  note: string | null
  at: string
}

export interface OrderDetails {
  id: string
  trackingNumber: string
  customerId: string
  customerName: string
  customerEmail: string
  origin: Address
  destination: Address
  serviceLevel: ServiceLevel
  status: ShipmentStatus
  price: number
  totalWeightKg: number
  items: OrderItem[]
  history: StatusChange[]
  allowedNextStatuses: ShipmentStatus[]
  createdAt: string
  updatedAt: string
  eTag: string
}

export interface PagedResult<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
  totalPages: number
}

export interface OrderStats {
  total: number
  byStatus: Record<ShipmentStatus, number>
  revenue: number
}

export interface Quote {
  serviceLevel: ServiceLevel
  weightKg: number
  price: number
  estimatedTransitDays: number
}

export interface GeoPoint {
  latitude: number
  longitude: number
}

export interface Place {
  address: string
  point: GeoPoint
}

export interface TrackingEvent {
  status: ShipmentStatus
  description: string
  point: GeoPoint | null
  at: string
}

export interface Weather {
  temperatureC: number
  windKph: number
  precipitationMm: number
  weatherCode: number
  summary: string
  delayRisk: 'Low' | 'Medium' | 'High'
  fetchedAt: string
}

export interface ShipmentView {
  trackingNumber: string
  status: ShipmentStatus
  origin: Place
  destination: Place
  currentPosition: GeoPoint | null
  progressPercent: number
  distanceKm: number
  destinationWeather: Weather | null
  events: TrackingEvent[]
  updatedAt: string
}

export interface ServiceStatus {
  name: string
  status: string
  durationMs: number
  details: { checks?: { name: string; status: string; durationMs: number; error?: string }[] } | null
}

export interface SystemStatusReport {
  status: string
  checkedAt: string
  services: ServiceStatus[]
}

export interface PositionUpdate {
  trackingNumber: string
  latitude: number
  longitude: number
  progressPercent: number
  at: string
}

export interface StatusUpdate {
  trackingNumber: string
  status: ShipmentStatus
  description: string
  at: string
}
