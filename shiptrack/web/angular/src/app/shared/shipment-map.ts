import { AfterViewInit, Component, effect, ElementRef, input, OnDestroy, viewChild } from '@angular/core';
import * as L from 'leaflet';
import type { GeoPoint, ShipmentStatus } from '../core/api.types';

export interface MapShipment {
  trackingNumber: string;
  status: ShipmentStatus;
  origin: GeoPoint;
  destination: GeoPoint;
  current: GeoPoint | null;
}

const toLatLng = (p: GeoPoint): L.LatLngTuple => [p.latitude, p.longitude];

/** Leaflet used directly (no wrapper library); redraws reactively when the `shipments` signal input changes. */
@Component({
  selector: 'st-shipment-map',
  template: `<div #host class="map" [style.height.px]="height()"></div>`,
})
export class ShipmentMap implements AfterViewInit, OnDestroy {
  readonly shipments = input.required<MapShipment[]>();
  readonly height = input(360);

  private readonly host = viewChild.required<ElementRef<HTMLDivElement>>('host');
  private map?: L.Map;
  private layer = L.layerGroup();
  private lastBoundsKey = '';

  constructor() {
    effect(() => this.draw(this.shipments()));
  }

  ngAfterViewInit(): void {
    this.map = L.map(this.host().nativeElement, { scrollWheelZoom: false }).setView([39.5, -98.35], 4);
    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
      attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors',
    }).addTo(this.map);
    this.layer.addTo(this.map);
    this.draw(this.shipments());
  }

  ngOnDestroy(): void {
    this.map?.remove();
  }

  private draw(list: MapShipment[]): void {
    if (!this.map) return;
    this.layer.clearLayers();

    for (const s of list) {
      L.polyline([toLatLng(s.origin), toLatLng(s.destination)], { color: '#64748b', dashArray: '6 8', weight: 2 }).addTo(this.layer);
      L.circleMarker(toLatLng(s.origin), { radius: 6, color: '#0f4c81', fillOpacity: 1 }).bindTooltip('Origin').addTo(this.layer);
      L.circleMarker(toLatLng(s.destination), { radius: 6, color: '#16a34a', fillOpacity: 1 }).bindTooltip('Destination').addTo(this.layer);
      if (s.current) {
        L.circleMarker(toLatLng(s.current), { radius: 9, color: '#f97316', fillColor: '#f97316', fillOpacity: 0.9 })
          .bindTooltip(s.trackingNumber, { permanent: list.length === 1, direction: 'top' })
          .addTo(this.layer);
      }
    }

    // Refit only when the set of routes changes, not on every live position tick.
    const points = list.flatMap((s) => [toLatLng(s.origin), toLatLng(s.destination)]);
    const key = JSON.stringify(points);
    if (points.length && key !== this.lastBoundsKey) {
      this.lastBoundsKey = key;
      this.map.fitBounds(L.latLngBounds(points), { padding: [32, 32], maxZoom: 10 });
    }
  }
}
