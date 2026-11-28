import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService, errorMessages } from '../core/api.service';
import type { OrderDetails, ShipmentStatus } from '../core/api.types';
import { SessionService } from '../core/session.service';
import { Spinner, StatusBadge, StatusLabelPipe } from '../shared/status-badge';
import { TrackingPanel } from '../shared/tracking-panel';

@Component({
  selector: 'st-order-detail-page',
  imports: [RouterLink, StatusBadge, StatusLabelPipe, Spinner, TrackingPanel, CurrencyPipe, DatePipe],
  template: `
    @if (loadError()) {
      <p class="error">{{ loadError() }}</p>
    } @else if (order(); as o) {
      <div class="page-header">
        <div>
          <a routerLink="/" class="muted">← Back to dashboard</a>
          <h1>Shipment <code>{{ o.trackingNumber }}</code></h1>
        </div>
        <st-status-badge [status]="o.status" />
      </div>

      <div class="grid-2 wide-left">
        <st-tracking-panel [trackingNumber]="o.trackingNumber" />

        <div class="stack">
          <section class="card">
            <header class="card-header"><h2>Order</h2></header>
            <dl class="details">
              <dt>Customer</dt><dd>{{ o.customerName }} <span class="muted">{{ o.customerEmail }}</span></dd>
              <dt>Service</dt><dd>{{ o.serviceLevel }}</dd>
              <dt>Weight</dt><dd>{{ o.totalWeightKg }} kg</dd>
              <dt>Price</dt><dd>{{ o.price | currency: 'USD' }}</dd>
              <dt>Booked</dt><dd>{{ o.createdAt | date: 'medium' }}</dd>
            </dl>
            <ul class="items">
              @for (i of o.items; track $index) {
                <li>{{ i.quantity }} × {{ i.description }} <span class="muted">({{ i.weightKg }} kg)</span></li>
              }
            </ul>
          </section>

          @if (session.isOperations() && o.allowedNextStatuses.length) {
            <section class="card">
              <header class="card-header"><h2>Dispatcher actions</h2></header>
              <label class="form">
                Note (optional)
                <input [value]="note()" (input)="note.set($any($event.target).value)" maxlength="500" placeholder="e.g. Left with reception" />
              </label>
              <div class="actions">
                @for (s of o.allowedNextStatuses; track s) {
                  <button [class]="s === 'Cancelled' ? 'btn danger' : 'btn primary'" [disabled]="busy()" (click)="advance(s)">
                    Mark {{ s | statusLabel }}
                  </button>
                }
              </div>
            </section>
          }

          @if (!session.isOperations() && o.status === 'Pending') {
            <section class="card">
              <header class="card-header"><h2>Changed your mind?</h2></header>
              <button class="btn danger" [disabled]="busy()" (click)="cancel()">Cancel shipment</button>
            </section>
          }

          @if (actionError()) {
            <p class="error" role="alert">{{ actionError() }}</p>
          }

          <section class="card">
            <header class="card-header"><h2>Status history</h2></header>
            <ol class="timeline">
              @for (h of history(); track $index) {
                <li>
                  <st-status-badge [status]="h.status" />
                  <span>{{ h.note }}</span>
                  <time class="muted">{{ h.at | date: 'medium' }}</time>
                </li>
              }
            </ol>
          </section>
        </div>
      </div>
    } @else {
      <st-spinner />
    }
  `,
})
export class OrderDetailPage implements OnInit {
  /** Bound from the :id route parameter (withComponentInputBinding). */
  readonly id = input.required<string>();

  protected readonly session = inject(SessionService);
  private readonly api = inject(ApiService);

  protected readonly order = signal<OrderDetails | null>(null);
  protected readonly history = computed(() => [...(this.order()?.history ?? [])].reverse());
  protected readonly note = signal('');
  protected readonly busy = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly actionError = signal<string | null>(null);

  ngOnInit(): void {
    this.load();
  }

  private load(): void {
    this.api.getOrder(this.id()).subscribe({
      next: (o) => this.order.set(o),
      error: (err) => this.loadError.set(errorMessages(err)[0]),
    });
  }

  advance(status: ShipmentStatus): void {
    const o = this.order();
    if (!o) return;
    this.run(this.api.updateStatus(o.id, status, this.note() || undefined, o.eTag));
  }

  cancel(): void {
    this.run(this.api.cancelOrder(this.id()));
  }

  private run(call: ReturnType<ApiService['getOrder']>): void {
    this.busy.set(true);
    this.actionError.set(null);
    call.subscribe({
      next: (o) => {
        this.order.set(o);
        this.note.set('');
        this.busy.set(false);
      },
      error: (err: HttpErrorResponse) => {
        this.busy.set(false);
        if (err.status === 409) {
          // Stale ETag: reload so the next attempt uses the latest version.
          this.actionError.set('Someone else updated this order. Reloaded the latest version — please try again.');
          this.load();
        } else this.actionError.set(errorMessages(err)[0]);
      },
    });
  }
}
