import { Component, inject, OnInit, signal } from '@angular/core';
import { Router } from '@angular/router';
import { ApiService } from '../core/api.service';
import { SessionService } from '../core/session.service';
import { Spinner } from '../shared/status-badge';

/** Receives tokens from the GitHub OAuth flow in the URL fragment (never sent to any server). */
@Component({
  selector: 'st-auth-callback',
  imports: [Spinner],
  template: `
    @if (error()) {
      <p class="error">{{ error() }}</p>
    } @else {
      <st-spinner label="Signing you in…" />
    }
  `,
})
export class AuthCallbackPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionService);
  private readonly router = inject(Router);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    const params = new URLSearchParams(location.hash.slice(1));
    history.replaceState(null, '', location.pathname);

    const accessToken = params.get('access_token');
    const refreshToken = params.get('refresh_token');
    if (!accessToken || !refreshToken) {
      this.error.set(params.get('error') ?? 'Sign-in was cancelled.');
      return;
    }

    this.session.set({ accessToken, refreshToken, user: { id: '', email: '', displayName: '', roles: [] } });
    this.api.me().subscribe({
      next: (user) => {
        this.session.set({ accessToken, refreshToken, user });
        void this.router.navigateByUrl('/');
      },
      error: () => this.error.set('Could not load your profile.'),
    });
  }
}
