import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { combineLatest, debounceTime, distinctUntilChanged, startWith, switchMap, timer } from 'rxjs';
import { ApiService } from '../core/api.service';
import { SHIPMENT_STATUSES, type OrderStats, type OrderSummary, type PagedResult, type ShipmentStatus } from '../core/api.types';
import { SessionService } from '../core/session.service';
import { Spinner, StatusBadge, StatusLabelPipe } from '../shared/status-badge';

@Component({
  selector: 'st-dashboard-page',
  imports: [RouterLink, StatusBadge, StatusLabelPipe, Spinner, CurrencyPipe, DatePipe],
  template: `
    <div class="page-header">
      <div>
        <h1>Welcome back, {{ session.user()?.displayName }}</h1>
        <p class="muted">{{ session.isOperations() ? 'Operations view: every shipment in the network.' : 'Your shipments at a glance.' }}</p>
      </div>
      <a routerLink="/orders/new" class="btn primary">+ New shipment</a>
    </div>

    <div class="stats">
      <div class="stat"><span class="stat-value">{{ stats()?.total ?? '–' }}</span><span class="stat-label">Total orders</span></div>
      @for (s of highlight; track s) {
        <div class="stat"><span class="stat-value">{{ stats()?.byStatus?.[s] ?? '–' }}</span><span class="stat-label">{{ s | statusLabel }}</span></div>
      }
      <div class="stat">
        <span class="stat-value">{{ stats() ? (stats()!.revenue | currency: 'USD') : '–' }}</span>
        <span class="stat-label">{{ session.isOperations() ? 'Revenue' : 'Spent' }}</span>
      </div>
    </div>

    <section class="card">
      <header class="card-header">
        <h2>Shipments</h2>
        <div class="filters">
          <input type="search" placeholder="Search tracking #, name, city" aria-label="Search shipments" [value]="search()" (input)="onSearch($event)" />
          <select aria-label="Filter by status" [value]="status()" (change)="onStatus($event)">
            <option value="">All statuses</option>
            @for (s of statuses; track s) {
              <option [value]="s">{{ s | statusLabel }}</option>
            }
          </select>
        </div>
      </header>

      @if (!orders()) {
        <st-spinner />
      } @else if (orders()!.items.length === 0) {
        <p class="empty">No shipments yet. <a routerLink="/orders/new">Book your first one →</a></p>
      } @else {
        <div class="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Tracking #</th>
                @if (session.isOperations()) { <th>Customer</th> }
                <th>Route</th><th>Service</th><th>Status</th><th class="num">Price</th><th>Booked</th>
              </tr>
            </thead>
            <tbody>
              @for (o of orders()!.items; track o.id) {
                <tr>
                  <td data-label="Tracking #"><a [routerLink]="['/orders', o.id]"><code>{{ o.trackingNumber }}</code></a></td>
                  @if (session.isOperations()) { <td data-label="Customer">{{ o.customerName }}</td> }
                  <td data-label="Route">{{ o.originCity }} → {{ o.destinationCity }}</td>
                  <td data-label="Service">{{ o.serviceLevel }}</td>
                  <td data-label="Status"><st-status-badge [status]="o.status" /></td>
                  <td data-label="Price" class="num">{{ o.price | currency: 'USD' }}</td>
                  <td data-label="Booked">{{ o.createdAt | date: 'medium' }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        @if (orders()!.totalPages > 1) {
          <div class="pager">
            <button class="btn" [disabled]="page() <= 1" (click)="page.set(page() - 1)">← Prev</button>
            <span>Page {{ orders()!.page }} of {{ orders()!.totalPages }} · {{ orders()!.totalCount }} total</span>
            <button class="btn" [disabled]="page() >= orders()!.totalPages" (click)="page.set(page() + 1)">Next →</button>
          </div>
        }
      }
    </section>
  `,
})
export class DashboardPage {
  protected readonly session = inject(SessionService);
  private readonly api = inject(ApiService);

  protected readonly statuses = SHIPMENT_STATUSES;
  protected readonly highlight: ShipmentStatus[] = ['InTransit', 'OutForDelivery', 'Delivered'];
  protected readonly status = signal<ShipmentStatus | ''>('');
  protected readonly search = signal('');
  protected readonly page = signal(1);
  protected readonly orders = signal<PagedResult<OrderSummary> | null>(null);
  protected readonly stats = signal<OrderStats | null>(null);
  protected readonly query = computed(() => ({ status: this.status(), page: this.page() }));

  constructor() {
    const destroyRef = inject(DestroyRef);
    const search$ = toObservable(this.search).pipe(debounceTime(300), distinctUntilChanged());

    // Re-query whenever filters change, and poll every 15 s for fresh statuses.
    combineLatest([toObservable(this.query), search$, timer(0, 15_000)])
      .pipe(
        switchMap(([q, search]) => this.api.listOrders({ ...q, search, pageSize: 10 })),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe((r) => this.orders.set(r));

    timer(0, 15_000)
      .pipe(
        startWith(0),
        switchMap(() => this.api.stats()),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe((s) => this.stats.set(s));
  }

  onSearch(e: Event): void {
    this.search.set((e.target as HTMLInputElement).value);
    this.page.set(1);
  }

  onStatus(e: Event): void {
    this.status.set((e.target as HTMLSelectElement).value as ShipmentStatus | '');
    this.page.set(1);
  }
}
