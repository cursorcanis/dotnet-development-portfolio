import { DatePipe, DecimalPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, DestroyRef, inject, input, OnInit, signal } from '@angular/core';
import { retry, throwError, timer } from 'rxjs';
import { ApiService } from '../core/api.service';
import type { ShipmentView, Weather } from '../core/api.types';
import { HubState, TrackingHubService } from '../core/tracking-hub.service';
import { ShipmentMap } from './shipment-map';
import { Spinner, StatusBadge } from './status-badge';

const RISK_CLASS = { Low: 'ok', Medium: 'warn', High: 'bad' } as const;

/** Map, progress, weather and timeline for one shipment, kept live via SignalR. */
@Component({
  selector: 'st-tracking-panel',
  imports: [ShipmentMap, StatusBadge, Spinner, DatePipe, DecimalPipe],
  template: `
    @if (error()) {
      <p class="error" role="alert">{{ error() }}</p>
    } @else if (shipment(); as s) {
      <div class="stack">
        <section class="card">
          <header class="card-header">
            <h2><code>{{ s.trackingNumber }}</code> <st-status-badge [status]="s.status" /></h2>
            <span class="live" [class]="'live live-' + hubState()">{{ hubState() === 'live' ? '● Live' : hubState() }}</span>
          </header>
          <st-shipment-map [shipments]="mapData()" />
          <div class="progress" aria-label="Route progress"><div class="progress-bar" [style.width.%]="s.progressPercent"></div></div>
          <div class="route-meta">
            <span><strong>From</strong> {{ s.origin.address }}</span>
            <span><strong>To</strong> {{ s.destination.address }}</span>
            <span>{{ s.progressPercent | number: '1.0-0' }}% of {{ s.distanceKm | number }} km</span>
          </div>
        </section>

        <div class="grid-2">
          <section class="card">
            <header class="card-header"><h2>Destination weather</h2></header>
            @if (weatherView(); as w) {
              <div class="weather">
                <span class="weather-temp">{{ w.temperatureC | number: '1.0-0' }}°C</span>
                <span>{{ w.summary }}</span>
                <span class="muted">Wind {{ w.windKph | number: '1.0-0' }} km/h · Rain {{ w.precipitationMm }} mm</span>
                <span class="pill" [class]="'pill ' + riskClass[w.delayRisk]">Delay risk: {{ w.delayRisk }}</span>
                <small class="muted">Open-Meteo · {{ w.fetchedAt | date: 'medium' }}</small>
              </div>
            } @else {
              <p class="muted">Weather provider unavailable.</p>
            }
          </section>

          <section class="card">
            <header class="card-header"><h2>Timeline</h2></header>
            <ol class="timeline">
              @for (e of s.events; track $index) {
                <li>
                  <st-status-badge [status]="e.status" />
                  <span>{{ e.description }}</span>
                  <time class="muted">{{ e.at | date: 'medium' }}</time>
                </li>
              }
            </ol>
          </section>
        </div>
      </div>
    } @else {
      <st-spinner label="Locating shipment…" />
    }
  `,
})
export class TrackingPanel implements OnInit {
  readonly trackingNumber = input.required<string>();

  private readonly api = inject(ApiService);
  private readonly hub = inject(TrackingHubService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly riskClass = RISK_CLASS;
  protected readonly shipment = signal<ShipmentView | null>(null);
  protected readonly weather = signal<Weather | null>(null);
  protected readonly error = signal<string | null>(null);
  protected hubState = signal<HubState>('connecting');

  protected readonly weatherView = computed(() => this.weather() ?? this.shipment()?.destinationWeather ?? null);
  protected readonly mapData = computed(() => {
    const s = this.shipment();
    return s
      ? [{ trackingNumber: s.trackingNumber, status: s.status, origin: s.origin.point, destination: s.destination.point, current: s.currentPosition }]
      : [];
  });

  ngOnInit(): void {
    const tn = this.trackingNumber();
    this.api
      .tracking(tn)
      // The tracking document is created asynchronously from the OrderCreated event: retry 404s briefly.
      .pipe(retry({ count: 5, delay: (err: HttpErrorResponse) => (err.status === 404 ? timer(1500) : throwError(() => err)) }))
      .subscribe({
        next: (s) => {
          this.shipment.set(s);
          this.api.refreshWeather(tn).subscribe({ next: (w) => this.weather.set(w), error: () => undefined });
        },
        error: (err: HttpErrorResponse) =>
          this.error.set(err.status === 404 ? 'No shipment found with that tracking number.' : 'Could not load tracking data.'),
      });

    const sub = this.hub.connect(
      { trackingNumber: tn },
      {
        position: (u) =>
          this.shipment.update((s) =>
            s ? { ...s, currentPosition: { latitude: u.latitude, longitude: u.longitude }, progressPercent: u.progressPercent } : s,
          ),
        status: (u) =>
          this.shipment.update((s) =>
            s ? { ...s, status: u.status, events: [{ status: u.status, description: u.description, point: null, at: u.at }, ...s.events] } : s,
          ),
      },
      this.destroyRef,
    );
    this.hubState = sub.state;
  }
}
