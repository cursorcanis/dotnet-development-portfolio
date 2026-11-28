import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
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
} from './api.types';

/** Browser URL of the gateway, used only for the full-page GitHub OAuth redirect. */
export const GATEWAY_URL = 'http://localhost:8080';

export interface OrderQuery {
  status?: ShipmentStatus | '';
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface CreateOrder {
  origin: Address;
  destination: Address;
  serviceLevel: ServiceLevel;
  items: OrderItem[];
}

/** Turns HttpErrorResponse + ASP.NET ProblemDetails into user-facing messages. */
export function errorMessages(err: unknown): string[] {
  if (!(err instanceof HttpErrorResponse)) return ['Unexpected error.'];
  if (err.status === 0) return ['Could not reach the server. Is the gateway running on :8080?'];
  const problem = err.error as { title?: string; detail?: string; errors?: Record<string, string[]> } | null;
  if (problem?.errors) return Object.values(problem.errors).flat();
  if (err.status === 401) return ['Invalid email or password.'];
  return [problem?.detail ?? problem?.title ?? `Request failed (${err.status})`];
}

@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  // ---- auth ----
  login = (email: string, password: string) => this.http.post<TokenResponse>('/api/auth/login', { email, password });
  register = (email: string, password: string, displayName: string) =>
    this.http.post<TokenResponse>('/api/auth/register', { email, password, displayName });
  logout = (refreshToken: string) => this.http.post<void>('/api/auth/logout', { refreshToken });
  me = () => this.http.get<UserProfile>('/api/auth/me');
  providers = () => this.http.get<string[]>('/api/auth/providers');

  // ---- orders ----
  listOrders(q: OrderQuery) {
    let params = new HttpParams().set('page', q.page ?? 1).set('pageSize', q.pageSize ?? 10);
    if (q.status) params = params.set('status', q.status);
    if (q.search) params = params.set('search', q.search);
    return this.http.get<PagedResult<OrderSummary>>('/api/orders', { params });
  }
  stats = () => this.http.get<OrderStats>('/api/orders/stats');
  getOrder = (id: string) => this.http.get<OrderDetails>(`/api/orders/${id}`);
  createOrder = (body: CreateOrder) => this.http.post<OrderDetails>('/api/orders', body);
  quote = (serviceLevel: ServiceLevel, weightKg: number) => this.http.post<Quote>('/api/orders/quote', { serviceLevel, weightKg });
  updateStatus = (id: string, status: ShipmentStatus, note: string | undefined, eTag: string) =>
    this.http.patch<OrderDetails>(`/api/orders/${id}/status`, { status, note }, { headers: { 'If-Match': `"${eTag}"` } });
  cancelOrder = (id: string) => this.http.post<OrderDetails>(`/api/orders/${id}/cancel`, {});

  // ---- tracking ----
  tracking = (tn: string) => this.http.get<ShipmentView>(`/api/tracking/${encodeURIComponent(tn)}`);
  refreshWeather = (tn: string) => this.http.get<Weather>(`/api/tracking/${encodeURIComponent(tn)}/weather`);
  activeShipments = () => this.http.get<ShipmentView[]>('/api/tracking/active');

  // ---- status ----
  systemStatus = () => this.http.get<SystemStatusReport>('/api/status');
}
