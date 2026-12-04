import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { AuthResponse } from './models';

const session = (token: string): AuthResponse => ({
  accessToken: token,
  expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
  email: 'lager@test.dk',
  role: 'Warehouse',
  permissions: ['stock.manage', 'orders.process', 'dashboard.view'],
});

describe('authInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let auth: AuthService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
    auth.replace(session('old-token'));
  });

  afterEach(() => backend.verify());

  it('attaches the token to our own API only', () => {
    http.get('/api/orders').subscribe();
    http.get('https://example.com/data').subscribe();

    expect(backend.expectOne('/api/orders').request.headers.get('Authorization')).toBe('Bearer old-token');
    expect(backend.expectOne('https://example.com/data').request.headers.has('Authorization')).toBe(false);
  });

  it('refreshes once on 401 and retries with the new token', async () => {
    const result = firstValueFrom(http.get<string[]>('/api/orders'));

    backend.expectOne('/api/orders').flush(null, { status: 401, statusText: 'Unauthorized' });

    const refresh = backend.expectOne('/api/auth/refresh');
    expect(refresh.request.headers.get('X-LagerFlow-Client')).toBe('web'); // CSRF header
    refresh.flush(session('new-token'));

    const retry = backend.expectOne('/api/orders');
    expect(retry.request.headers.get('Authorization')).toBe('Bearer new-token');
    retry.flush(['ok']);

    expect(await result).toEqual(['ok']);
  });

  it('shares one refresh call between parallel 401s', () => {
    // a second refresh would present the already rotated token, which the API
    // treats as theft and answers by killing the whole session
    http.get('/api/orders').subscribe();
    http.get('/api/dashboard').subscribe();

    backend.expectOne('/api/orders').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/dashboard').flush(null, { status: 401, statusText: 'Unauthorized' });

    backend.expectOne('/api/auth/refresh').flush(session('new-token')); // expectOne fails if there are two

    backend.expectOne('/api/orders').flush([]);
    backend.expectOne('/api/dashboard').flush({});
  });

  it('signs out when the refresh fails', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const result = firstValueFrom(http.get('/api/orders')).catch(e => e.status);

    backend.expectOne('/api/orders').flush(null, { status: 401, statusText: 'Unauthorized' });
    backend.expectOne('/api/auth/refresh').flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(await result).toBe(401);
    expect(navigate).toHaveBeenCalledWith(['/login']);
    expect(auth.isLoggedIn()).toBe(false);
  });

  it('does not try to refresh when a login attempt fails', async () => {
    const result = firstValueFrom(http.post('/api/auth/login', {})).catch(e => e.status);

    backend.expectOne('/api/auth/login').flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(await result).toBe(401);
    backend.expectNone('/api/auth/refresh');
  });
});
