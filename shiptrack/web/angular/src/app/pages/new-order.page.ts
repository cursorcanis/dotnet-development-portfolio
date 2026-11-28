import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormArray, FormGroup, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { catchError, debounceTime, filter, map, of, startWith, switchMap } from 'rxjs';
import { ApiService, errorMessages } from '../core/api.service';
import { SERVICE_LEVELS, type Quote, type ServiceLevel } from '../core/api.types';

@Component({
  selector: 'st-new-order-page',
  imports: [ReactiveFormsModule, CurrencyPipe, DecimalPipe],
  template: `
    <h1>Book a shipment</h1>
    <form class="grid-2" [formGroup]="form" (ngSubmit)="submit()">
      <section class="card">
        <header class="card-header"><h2>Addresses</h2></header>
        <div class="form">
          @for (part of addressParts; track part.key) {
            <fieldset [formGroupName]="part.key">
              <legend>{{ part.legend }}</legend>
              <label>Street <input formControlName="line1" maxlength="200" /></label>
              <div class="row">
                <label>City <input formControlName="city" maxlength="100" /></label>
                <label>Postal code <input formControlName="postalCode" maxlength="20" /></label>
                <label>Country <input formControlName="country" maxlength="60" /></label>
              </div>
            </fieldset>
          }
        </div>
      </section>

      <div class="stack">
        <section class="card">
          <header class="card-header"><h2>Parcel contents</h2></header>
          <div class="form" formArrayName="items">
            @for (item of items.controls; track item; let i = $index) {
              <div class="row item-row" [formGroupName]="i">
                <label class="grow">Description <input formControlName="description" maxlength="200" /></label>
                <label>Qty <input type="number" formControlName="quantity" min="1" max="1000" /></label>
                <label>kg each <input type="number" formControlName="weightKg" min="0.01" step="0.01" max="1000" /></label>
                @if (items.length > 1) {
                  <button type="button" class="btn icon" aria-label="Remove item" (click)="items.removeAt(i)">✕</button>
                }
              </div>
            }
            <button type="button" class="btn" (click)="addItem()">+ Add item</button>
          </div>
        </section>

        <section class="card">
          <header class="card-header"><h2>Service &amp; price</h2></header>
          <div class="segmented" role="radiogroup" aria-label="Service level">
            @for (level of levels; track level) {
              <label [class.active]="form.controls.serviceLevel.value === level">
                <input type="radio" formControlName="serviceLevel" [value]="level" /> {{ level }}
              </label>
            }
          </div>
          <div class="quote">
            <span>{{ totalWeight() | number: '1.2-2' }} kg total</span>
            <strong>{{ quote() ? (quote()!.price | currency: 'USD') : '—' }}</strong>
            @if (quote(); as q) { <span class="muted">~{{ q.estimatedTransitDays }} day(s) in transit</span> }
          </div>
          @for (m of errors(); track m) { <p class="error">{{ m }}</p> }
          <button class="btn primary wide" [disabled]="busy() || form.invalid">{{ busy() ? 'Booking…' : 'Book shipment' }}</button>
        </section>
      </div>
    </form>
  `,
})
export class NewOrderPage {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);

  protected readonly levels = SERVICE_LEVELS;
  protected readonly addressParts = [
    { key: 'origin', legend: 'Pick up from' },
    { key: 'destination', legend: 'Deliver to' },
  ] as const;
  protected readonly busy = signal(false);
  protected readonly errors = signal<string[]>([]);
  protected readonly quote = signal<Quote | null>(null);
  protected readonly totalWeight = signal(1);

  private address(line1 = '', city = '', postalCode = '') {
    return this.fb.group({
      line1: [line1, [Validators.required, Validators.maxLength(200)]],
      city: [city, [Validators.required, Validators.maxLength(100)]],
      postalCode: [postalCode, [Validators.required, Validators.maxLength(20)]],
      country: ['USA', [Validators.required, Validators.maxLength(60)]],
    });
  }

  private item() {
    return this.fb.group({
      description: ['', [Validators.required, Validators.maxLength(200)]],
      quantity: [1, [Validators.required, Validators.min(1), Validators.max(1000)]],
      weightKg: [1, [Validators.required, Validators.min(0.01), Validators.max(1000)]],
    });
  }

  protected readonly form = this.fb.group({
    origin: this.address('55 Trinity Ave SW', 'Atlanta', '30303'),
    destination: this.address(),
    serviceLevel: this.fb.control<ServiceLevel>('Standard'),
    items: this.fb.array([this.item()]),
  });

  get items(): FormArray<FormGroup> {
    return this.form.controls.items as unknown as FormArray<FormGroup>;
  }

  constructor() {
    // Live price quote from the Orders API as the parcel changes.
    this.form.valueChanges
      .pipe(
        startWith(this.form.getRawValue()),
        map(() => this.form.getRawValue()),
        map((v) => ({ level: v.serviceLevel, weight: v.items.reduce((s, i) => s + (Number(i.weightKg) || 0) * (Number(i.quantity) || 0), 0) })),
        debounceTime(250),
        filter((v) => {
          this.totalWeight.set(v.weight);
          return v.weight > 0;
        }),
        // catchError inside switchMap so one failed quote doesn't end the stream.
        switchMap((v) => this.api.quote(v.level, v.weight).pipe(catchError(() => of(null)))),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((q) => this.quote.set(q));
  }

  addItem(): void {
    this.form.controls.items.push(this.item());
  }

  submit(): void {
    this.busy.set(true);
    this.errors.set([]);
    this.api.createOrder(this.form.getRawValue()).subscribe({
      next: (order) => void this.router.navigate(['/orders', order.id]),
      error: (err) => {
        this.errors.set(errorMessages(err));
        this.busy.set(false);
      },
    });
  }
}
