import { api } from './client'
import type {
  Address,
  OrderDetails,
  OrderItem,
  OrderStats,
  OrderSummary,
  PagedResult,
  Quote,
  ServiceLevel,
  ShipmentStatus,
  ShipmentView,
  SystemStatusReport,
  TokenResponse,
  UserProfile,
  Weather,
} from './types'

export const authApi = {
  login: (email: string, password: string) =>
    api<TokenResponse>('/api/auth/login', { method: 'POST', body: { email, password } }),
  register: (email: string, password: string, displayName: string) =>
    api<TokenResponse>('/api/auth/register', { method: 'POST', body: { email, password, displayName } }),
  logout: (refreshToken: string) => api<void>('/api/auth/logout', { method: 'POST', body: { refreshToken } }),
  me: () => api<UserProfile>('/api/auth/me'),
  providers: () => api<string[]>('/api/auth/providers'),
}

export interface OrderQuery {
  status?: ShipmentStatus
  search?: string
  page?: number
  pageSize?: number
}

export interface CreateOrder {
  origin: Address
  destination: Address
  serviceLevel: ServiceLevel
  items: OrderItem[]
}

export const ordersApi = {
  list: (q: OrderQuery) => {
    const params = new URLSearchParams()
    if (q.status) params.set('status', q.status)
    if (q.search) params.set('search', q.search)
    params.set('page', String(q.page ?? 1))
    params.set('pageSize', String(q.pageSize ?? 10))
    return api<PagedResult<OrderSummary>>(`/api/orders?${params}`)
  },
  stats: () => api<OrderStats>('/api/orders/stats'),
  get: (id: string) => api<OrderDetails>(`/api/orders/${id}`),
  create: (body: CreateOrder) => api<OrderDetails>('/api/orders', { method: 'POST', body }),
  quote: (serviceLevel: ServiceLevel, weightKg: number) =>
    api<Quote>('/api/orders/quote', { method: 'POST', body: { serviceLevel, weightKg } }),
  updateStatus: (id: string, status: ShipmentStatus, note: string | undefined, eTag: string) =>
    api<OrderDetails>(`/api/orders/${id}/status`, {
      method: 'PATCH',
      body: { status, note },
      headers: { 'If-Match': `"${eTag}"` },
    }),
  cancel: (id: string) => api<OrderDetails>(`/api/orders/${id}/cancel`, { method: 'POST' }),
}

export const trackingApi = {
  get: (trackingNumber: string) => api<ShipmentView>(`/api/tracking/${encodeURIComponent(trackingNumber)}`),
  refreshWeather: (trackingNumber: string) =>
    api<Weather>(`/api/tracking/${encodeURIComponent(trackingNumber)}/weather`),
  active: () => api<ShipmentView[]>('/api/tracking/active'),
}

export const statusApi = {
  get: () => api<SystemStatusReport>('/api/status'),
}
