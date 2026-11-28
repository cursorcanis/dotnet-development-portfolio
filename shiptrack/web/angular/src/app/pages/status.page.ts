import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { catchError, of, switchMap, timer } from 'rxjs';
import { ApiService } from '../core/api.service';
import type { SystemStatusReport } from '../core/api.types';
import { Spinner } from '../shared/status-badge';

const CLASS: Record<string, string> = { Healthy: 'ok', Degraded: 'warn' };

/** Aggregated /health/ready of every microservice, via the gateway's /api/status endpoint. */
@Component({
  selector: 'st-status-page',
  imports: [Spinner, DatePipe, DecimalPipe],
  template: `
    @if (unreachable()) {
      <p class="error">Gateway unreachable — is the stack running? (docker compose up)</p>
    } @else if (report(); as r) {
      <div class="page-header">
        <h1>System status</h1>
        <span [class]="'pill ' + css(r.status)">{{ r.status }}</span>
      </div>
      <p class="muted">Checked {{ r.checkedAt | date: 'medium' }} · refreshes every 10 s · full traces at http://localhost:18888</p>
      <div class="status-grid">
        @for (s of r.services; track s.name) {
          <section class="card">
            <header class="card-header">
              <h2>{{ s.name }}</h2>
              <span [class]="'pill ' + css(s.status)">{{ s.status }}</span>
            </header>
            <p class="muted">{{ s.durationMs | number: '1.0-0' }} ms</p>
            <ul class="checks">
              @for (c of s.details?.checks ?? []; track c.name) {
                <li>
                  <span [class]="'dot ' + css(c.status)" aria-hidden="true"></span> {{ c.name }}
                  <span class="muted"> · {{ c.durationMs | number: '1.0-0' }} ms</span>
                  @if (c.error) { <div class="error small">{{ c.error }}</div> }
                </li>
              }
            </ul>
          </section>
        }
      </div>
    } @else {
      <st-spinner />
    }
  `,
})
export class StatusPage {
  protected readonly report = signal<SystemStatusReport | null>(null);
  protected readonly unreachable = signal(false);
  private readonly api = inject(ApiService);

  constructor() {
    timer(0, 10_000)
      .pipe(
        switchMap(() => this.api.systemStatus().pipe(catchError(() => of(null)))),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((r) => {
        this.unreachable.set(r === null);
        if (r) this.report.set(r);
      });
  }

  css(status: string): string {
    return CLASS[status] ?? 'bad';
  }
}
