import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { authInterceptor } from './auth.interceptor';
import { SessionService } from './session.service';

const user = { id: 'u1', email: 'a@b.c', displayName: 'A', roles: ['Customer'] };

describe('authInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let session: SessionService;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    session = TestBed.inject(SessionService);
  });

  afterEach(() => backend.verify());

  it('adds the bearer token', () => {
    session.set({ accessToken: 'access-1', refreshToken: 'refresh-1', user });
    http.get('/api/orders').subscribe();
    const req = backend.expectOne('/api/orders');
    expect(req.request.headers.get('Authorization')).toBe('Bearer access-1');
    req.flush([]);
  });

  it('refreshes on 401 and replays the request with the new token', () => {
    session.set({ accessToken: 'expired', refreshToken: 'refresh-1', user });
    let result: unknown;
    http.get('/api/orders').subscribe((r) => (result = r));

    backend.expectOne('/api/orders').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/auth/refresh').flush({ accessToken: 'access-2', refreshToken: 'refresh-2', expiresAt: '', user });
    const retried = backend.expectOne('/api/orders');
    expect(retried.request.headers.get('Authorization')).toBe('Bearer access-2');
    retried.flush({ ok: true });

    expect(result).toEqual({ ok: true });
    expect(session.session()?.refreshToken).toBe('refresh-2');
  });

  it('signs out when the refresh token is rejected', () => {
    session.set({ accessToken: 'expired', refreshToken: 'revoked', user });
    let failed = false;
    http.get('/api/orders').subscribe({ error: () => (failed = true) });

    backend.expectOne('/api/orders').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/auth/refresh').flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(failed).toBe(true);
    expect(session.session()).toBeNull();
  });
});
