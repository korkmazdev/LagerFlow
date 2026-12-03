import { HttpClient, HttpHeaders } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, finalize, map, Observable, of, shareReplay, tap } from 'rxjs';
import { AuthResponse, MfaRequired, Permission } from './models';

// Required by the API on the cookie endpoints. A form post from another site
// can't add custom headers, so this (plus SameSite=Strict) blocks CSRF.
const CLIENT_HEADER = new HttpHeaders({ 'X-LagerFlow-Client': 'web' });

@Injectable({ providedIn: 'root' })
export class AuthService {
  private http = inject(HttpClient);
  private router = inject(Router);

  // The access token lives in memory only - never in local/sessionStorage, so an
  // XSS bug can't lift it from storage. A page reload loses it; restore() then gets
  // a new one using the httpOnly refresh cookie, which JS can't read at all.
  private session = signal<AuthResponse | null>(null);
  private refreshing: Observable<boolean> | null = null;

  readonly email = computed(() => this.session()?.email ?? '');
  readonly role = computed(() => this.session()?.role ?? '');
  readonly permissions = computed(() => new Set(this.session()?.permissions ?? []));
  readonly isLoggedIn = computed(() => this.session() !== null);
  /** Admin + warehouse: people who work on the backoffice side rather than shop. */
  readonly isStaff = computed(() => this.can('dashboard.view'));

  get token(): string | null {
    return this.session()?.accessToken ?? null;
  }

  /** UX only - the API checks the same permission on every request. */
  can(permission: Permission): boolean {
    return this.permissions().has(permission);
  }

  /** Either signs in, or (2FA on) returns a challenge to answer with {@link verifyMfa}. */
  login(email: string, password: string): Observable<AuthResponse | MfaRequired> {
    return this.http.post<AuthResponse | MfaRequired>('/api/auth/login', { email, password }).pipe(
      tap(r => {
        if (!('mfaRequired' in r)) this.session.set(r);
      }),
    );
  }

  verifyMfa(challengeToken: string, code: string): Observable<AuthResponse> {
    return this.http.post<AuthResponse>('/api/auth/mfa/verify', { challengeToken, code }).pipe(tap(r => this.session.set(r)));
  }

  register(email: string, password: string): Observable<AuthResponse> {
    return this.http.post<AuthResponse>('/api/auth/register', { email, password }).pipe(tap(r => this.session.set(r)));
  }

  /** Use the refresh cookie to get a new access token. Emits false if there is no valid session. */
  refresh(): Observable<boolean> {
    // several requests can hit a 401 at once - share one refresh call, otherwise the
    // second call would present an already-rotated token and trip reuse detection
    this.refreshing ??= this.http.post<AuthResponse>('/api/auth/refresh', null, { headers: CLIENT_HEADER }).pipe(
      tap(r => this.session.set(r)),
      map(() => true),
      catchError(() => {
        this.session.set(null);
        return of(false);
      }),
      finalize(() => (this.refreshing = null)),
      shareReplay(1),
    );
    return this.refreshing;
  }

  /** Called once at startup so a reload doesn't log you out. */
  restore(): Observable<boolean> {
    return this.refresh();
  }

  /** Swap in a fresh token after e.g. a password change. */
  replace(res: AuthResponse) {
    this.session.set(res);
  }

  logout(): void {
    this.http.post('/api/auth/logout', null, { headers: CLIENT_HEADER }).subscribe({ error: () => {} });
    this.clear();
  }

  /** Forget the session locally (server side already revoked it). */
  clear(): void {
    // leave the page first: dropping the session while still on e.g. /account re-renders
    // the layout around the old page, which then fires its requests again without a token
    this.router.navigate(['/login']).finally(() => this.session.set(null));
  }
}
