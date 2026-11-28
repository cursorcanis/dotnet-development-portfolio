import { HttpBackend, HttpClient, HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, finalize, map, Observable, shareReplay, switchMap, throwError } from 'rxjs';
import type { TokenResponse } from './api.types';
import { SessionService } from './session.service';

let refreshInFlight$: Observable<string> | null = null;

const withToken = (req: HttpRequest<unknown>, token: string | undefined) =>
  token ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;

/**
 * Adds the bearer token; on a 401 performs exactly one refresh (shared by concurrent requests)
 * and replays the original request. A failed refresh signs the user out.
 */
export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const session = inject(SessionService);
  // HttpBackend bypasses interceptors, so the refresh call cannot recurse into this function.
  const raw = new HttpClient(inject(HttpBackend));

  const isAuthCall = req.url.startsWith('/api/auth/refresh') || req.url.startsWith('/api/auth/login');

  return next(withToken(req, session.session()?.accessToken)).pipe(
    catchError((err: unknown) => {
      const current = session.session();
      if (!(err instanceof HttpErrorResponse) || err.status !== 401 || isAuthCall || !current?.refreshToken) {
        return throwError(() => err);
      }

      refreshInFlight$ ??= raw.post<TokenResponse>('/api/auth/refresh', { refreshToken: current.refreshToken }).pipe(
        map((tokens) => {
          session.setFromTokens(tokens);
          return tokens.accessToken;
        }),
        catchError((refreshErr: unknown) => {
          session.set(null);
          return throwError(() => refreshErr);
        }),
        finalize(() => (refreshInFlight$ = null)),
        shareReplay(1),
      );

      return refreshInFlight$.pipe(switchMap((token) => next(withToken(req, token))));
    }),
  );
};
