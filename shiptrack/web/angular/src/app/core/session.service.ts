import { computed, Injectable, signal } from '@angular/core';
import type { TokenResponse, UserProfile } from './api.types';

export interface Session {
  accessToken: string;
  refreshToken: string;
  user: UserProfile;
}

const STORAGE_KEY = 'shiptrack.session';

/** Holds the signed-in session as a signal and mirrors it to localStorage. */
@Injectable({ providedIn: 'root' })
export class SessionService {
  private readonly state = signal<Session | null>(this.read());

  readonly session = this.state.asReadonly();
  readonly user = computed(() => this.state()?.user ?? null);
  readonly isAuthenticated = computed(() => this.state() !== null);
  readonly isOperations = computed(() => !!this.state()?.user.roles.some((r) => r === 'Dispatcher' || r === 'Admin'));

  set(session: Session | null): void {
    this.state.set(session);
    try {
      if (session) localStorage.setItem(STORAGE_KEY, JSON.stringify(session));
      else localStorage.removeItem(STORAGE_KEY);
    } catch {
      /* storage unavailable — keep in memory */
    }
  }

  setFromTokens(t: TokenResponse): void {
    this.set({ accessToken: t.accessToken, refreshToken: t.refreshToken, user: t.user });
  }

  private read(): Session | null {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      return raw ? (JSON.parse(raw) as Session) : null;
    } catch {
      return null;
    }
  }
}
