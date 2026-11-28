import { Component, computed, inject, input, linkedSignal } from '@angular/core';
import { Router } from '@angular/router';
import { TrackingPanel } from '../shared/tracking-panel';

/** Public tracking lookup: no sign-in needed, just like a courier website. */
@Component({
  selector: 'st-track-page',
  imports: [TrackingPanel],
  template: `
    <h1>Track a shipment</h1>
    <section class="card">
      <form class="search-bar" (submit)="submit($event)">
        <input
          aria-label="Tracking number"
          placeholder="e.g. ST2611284K7QZP2M"
          [value]="value()"
          (input)="value.set($any($event.target).value)"
          pattern="[A-Za-z0-9]{16}"
          title="16 characters, starting with ST"
        />
        <button class="btn primary">Track</button>
      </form>
    </section>
    @if (normalized(); as tn) {
      <!-- @for with a single item re-creates the panel when the tracking number changes. -->
      @for (key of [tn]; track key) {
        <st-tracking-panel [trackingNumber]="key" />
      }
    }
  `,
})
export class TrackPage {
  readonly trackingNumber = input<string>();
  private readonly router = inject(Router);

  protected readonly value = linkedSignal(() => this.trackingNumber() ?? '');
  protected readonly normalized = computed(() => this.trackingNumber()?.toUpperCase());

  submit(e: Event): void {
    e.preventDefault();
    const tn = this.value().trim().toUpperCase();
    if (tn) void this.router.navigate(['/track', tn]);
  }
}
