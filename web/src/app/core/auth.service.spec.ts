import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from './auth.service';

describe('AuthService', () => {
  let auth: AuthService;
  let backend: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    auth = TestBed.inject(AuthService);
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => backend.verify());

  it('keeps the token in memory, not in web storage', () => {
    auth.login('a@test.dk', 'a-long-password').subscribe();
    backend.expectOne('/api/auth/login').flush({
      accessToken: 'secret-token', expiresAtUtc: '', email: 'a@test.dk', role: 'User', permissions: [],
    });

    expect(auth.token).toBe('secret-token');
    expect(JSON.stringify({ ...localStorage, ...sessionStorage })).not.toContain('secret-token');
  });

  it('does not start a session while the 2FA code is still missing', () => {
    let answer: unknown;
    auth.login('a@test.dk', 'a-long-password').subscribe(r => (answer = r));
    backend.expectOne('/api/auth/login').flush({ mfaRequired: true, challengeToken: 'challenge' });

    expect(answer).toEqual({ mfaRequired: true, challengeToken: 'challenge' });
    expect(auth.isLoggedIn()).toBe(false);
  });

  it('derives what the UI may show from the permissions in the response', () => {
    auth.replace({
      accessToken: 't', expiresAtUtc: '', email: 'w@test.dk', role: 'Warehouse',
      permissions: ['stock.manage', 'orders.process', 'dashboard.view'],
    });

    expect(auth.can('stock.manage')).toBe(true);
    expect(auth.can('catalog.manage')).toBe(false);
    expect(auth.can('users.manage')).toBe(false);
    expect(auth.isStaff()).toBe(true);
  });
});
