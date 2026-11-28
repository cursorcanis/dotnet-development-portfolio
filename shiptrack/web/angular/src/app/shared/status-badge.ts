import { Component, computed, input, Pipe, PipeTransform } from '@angular/core';
import type { ShipmentStatus } from '../core/api.types';

const LABELS: Record<ShipmentStatus, string> = {
  Pending: 'Pending',
  PickedUp: 'Picked up',
  InTransit: 'In transit',
  OutForDelivery: 'Out for delivery',
  Delivered: 'Delivered',
  Cancelled: 'Cancelled',
};

export const statusLabel = (s: ShipmentStatus) => LABELS[s] ?? s;

@Pipe({ name: 'statusLabel' })
export class StatusLabelPipe implements PipeTransform {
  transform(value: ShipmentStatus): string {
    return statusLabel(value);
  }
}

@Component({
  selector: 'st-status-badge',
  template: `<span class="badge" [class]="'badge badge-' + css()">{{ label() }}</span>`,
})
export class StatusBadge {
  readonly status = input.required<ShipmentStatus>();
  protected readonly css = computed(() => this.status().toLowerCase());
  protected readonly label = computed(() => statusLabel(this.status()));
}

@Component({
  selector: 'st-spinner',
  template: `<div class="spinner" role="status" aria-live="polite"><span class="spinner-dot" aria-hidden="true"></span> {{ label() }}</div>`,
})
export class Spinner {
  readonly label = input('Loading…');
}
