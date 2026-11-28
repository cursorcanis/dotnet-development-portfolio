import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { ApiService, errorMessages, GATEWAY_URL } from '../core/api.service';
import { SessionService } from '../core/session.service';

const DEMO = [
  { email: 'customer@shiptrack.local', role: 'Customer' },
  { email: 'dispatcher@shiptrack.local', role: 'Dispatcher' },
  { email: 'admin@shiptrack.local', role: 'Admin' },
];

@Component({
  selector: 'st-login-page',
  imports: [ReactiveFormsModule],
  template: `
    <div class="auth-layout">
      <section class="card">
        <header class="card-header"><h2>{{ mode() === 'login' ? 'Sign in' : 'Create an account' }}</h2></header>
        <form class="form" [formGroup]="form" (ngSubmit)="submit()">
          @if (mode() === 'register') {
            <label>Display name <input formControlName="displayName" maxlength="100" autocomplete="name" /></label>
          }
          <label>Email <input type="email" formControlName="email" autocomplete="email" /></label>
          <label>
            Password
            <input type="password" formControlName="password" [attr.autocomplete]="mode() === 'login' ? 'current-password' : 'new-password'" />
          </label>
          @for (m of errors(); track m) {
            <p class="error" role="alert">{{ m }}</p>
          }
          <button class="btn primary" [disabled]="busy() || form.invalid">
            {{ busy() ? 'Please wait…' : mode() === 'login' ? 'Sign in' : 'Create account' }}
          </button>
        </form>
        @if (githubEnabled()) {
          <a class="btn github" [href]="githubUrl">Continue with GitHub</a>
        }
        <p class="muted">
          {{ mode() === 'login' ? 'New here?' : 'Already registered?' }}
          <button class="link" type="button" (click)="toggleMode()">{{ mode() === 'login' ? 'Create an account' : 'Sign in' }}</button>
        </p>
      </section>

      <section class="card">
        <header class="card-header"><h2>Demo accounts</h2></header>
        <p class="muted">Seeded by the Identity service in Development. Password: <code>Passw0rd!</code></p>
        <ul class="demo-list">
          @for (d of demo; track d.email) {
            <li>
              <button class="btn" type="button" (click)="useDemo(d.email)">Use {{ d.role }}</button>
              <code>{{ d.email }}</code>
            </li>
          }
        </ul>
      </section>
    </div>
  `,
})
export class LoginPage {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionService);
  private readonly router = inject(Router);
  private readonly returnUrl = inject(ActivatedRoute).snapshot.queryParamMap.get('returnUrl') ?? '/';

  protected readonly demo = DEMO;
  protected readonly mode = signal<'login' | 'register'>('login');
  protected readonly busy = signal(false);
  protected readonly errors = signal<string[]>([]);
  protected readonly githubEnabled = signal(false);
  protected readonly githubUrl = `${GATEWAY_URL}/api/auth/external/github?returnUrl=${encodeURIComponent(`${location.origin}/auth/callback`)}`;

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(8)]],
    displayName: [''],
  });

  constructor() {
    this.api.providers().subscribe({ next: (p) => this.githubEnabled.set(p.includes('github')), error: () => undefined });
  }

  toggleMode(): void {
    const next = this.mode() === 'login' ? 'register' : 'login';
    this.mode.set(next);
    const name = this.form.controls.displayName;
    name.setValidators(next === 'register' ? [Validators.required, Validators.maxLength(100)] : []);
    name.updateValueAndValidity();
  }

  useDemo(email: string): void {
    if (this.mode() === 'register') this.toggleMode();
    this.form.patchValue({ email, password: 'Passw0rd!' });
  }

  submit(): void {
    const { email, password, displayName } = this.form.getRawValue();
    this.busy.set(true);
    this.errors.set([]);
    const call = this.mode() === 'login' ? this.api.login(email, password) : this.api.register(email, password, displayName);
    call.subscribe({
      next: (tokens) => {
        this.session.setFromTokens(tokens);
        void this.router.navigateByUrl(this.returnUrl);
      },
      error: (err) => {
        this.errors.set(errorMessages(err));
        this.busy.set(false);
      },
    });
  }
}
