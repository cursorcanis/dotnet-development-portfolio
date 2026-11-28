import { DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService } from '../core/api.service';
import type { ShipmentView } from '../core/api.types';
import { HubState, TrackingHubService } from '../core/tracking-hub.service';
import { ShipmentMap } from '../shared/shipment-map';
import { Spinner, StatusBadge } from '../shared/status-badge';

/** Dispatcher view of every active shipment, updated live over SignalR. */
@Component({
  selector: 'st-fleet-page',
  imports: [RouterLink, ShipmentMap, StatusBadge, Spinner, DecimalPipe],
  template: `
    <h1>Fleet map</h1>
    @if (fleet(); as list) {
      <section class="card">
        <header class="card-header">
          <h2>{{ list.length }} active shipments</h2>
          <span [class]="'live live-' + hubState()">{{ hubState() === 'live' ? '● Live' : hubState() }}</span>
        </header>
        <st-shipment-map [shipments]="mapData()" [height]="480" />
      </section>
      <section class="card">
        <header class="card-header"><h2>Active shipments</h2></header>
        <div class="table-wrap">
          <table>
            <thead><tr><th>Tracking #</th><th>Status</th><th>Destination</th><th class="num">Progress</th></tr></thead>
            <tbody>
              @for (s of list; track s.trackingNumber) {
                <tr>
                  <td data-label="Tracking #"><a [routerLink]="['/track', s.trackingNumber]"><code>{{ s.trackingNumber }}</code></a></td>
                  <td data-label="Status"><st-status-badge [status]="s.status" /></td>
                  <td data-label="Destination">{{ s.destination.address }}</td>
                  <td data-label="Progress" class="num">{{ s.progressPercent | number: '1.0-0' }}%</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </section>
    } @else {
      <st-spinner />
    }
  `,
})
export class FleetPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly hub = inject(TrackingHubService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly fleet = signal<ShipmentView[] | null>(null);
  protected hubState = signal<HubState>('connecting');
  protected readonly mapData = computed(() =>
    (this.fleet() ?? []).map((s) => ({
      trackingNumber: s.trackingNumber,
      status: s.status,
      origin: s.origin.point,
      destination: s.destination.point,
      current: s.currentPosition,
    })),
  );

  ngOnInit(): void {
    this.load();
    const sub = this.hub.connect(
      { fleet: true },
      {
        position: (u) =>
          this.fleet.update((list) =>
            list?.map((s) =>
              s.trackingNumber === u.trackingNumber
                ? { ...s, currentPosition: { latitude: u.latitude, longitude: u.longitude }, progressPercent: u.progressPercent }
                : s,
            ) ?? null,
          ),
        status: (u) => {
          if (u.status === 'Delivered' || u.status === 'Cancelled') this.load();
          else this.fleet.update((list) => list?.map((s) => (s.trackingNumber === u.trackingNumber ? { ...s, status: u.status } : s)) ?? null);
        },
      },
      this.destroyRef,
    );
    this.hubState = sub.state;
  }

  private load(): void {
    this.api.activeShipments().subscribe((list) => this.fleet.set(list));
  }
}
