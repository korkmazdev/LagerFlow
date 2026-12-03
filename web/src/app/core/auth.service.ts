import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';
import { AuthResponse } from './models';

interface Session {
  token: string;
  expiresAt: number;
  email: string;
  role: string;
}

const STORAGE_KEY = 'lagerflow.session';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private http = inject(HttpClient);
  private router = inject(Router);

  // sessionStorage rather than localStorage: the token is gone when the tab
  // closes. It is still readable by JS, so the real protection against token
  // theft is not having XSS (Angular escapes bindings by default + CSP).
  // An httpOnly cookie would be the next step up.
  private session = signal<Session | null>(this.load());

  readonly email = computed(() => this.session()?.email ?? '');
  readonly role = computed(() => this.session()?.role ?? '');
  readonly isAdmin = computed(() => this.role() === 'Admin');
  readonly isLoggedIn = computed(() => {
    const s = this.session();
    return !!s && s.expiresAt > Date.now();
  });

  get token(): string | null {
    return this.isLoggedIn() ? this.session()!.token : null;
  }

  login(email: string, password: string): Observable<AuthResponse> {
    return this.http.post<AuthResponse>('/api/auth/login', { email, password })
      .pipe(tap(res => this.start(email, res)));
  }

  // the API logs you in straight away after registering, so we get a token back here too
  register(email: string, password: string): Observable<AuthResponse> {
    return this.http.post<AuthResponse>('/api/auth/register', { email, password })
      .pipe(tap(res => this.start(email, res)));
  }

  private start(email: string, res: AuthResponse) {
    const s: Session = {
      token: res.accessToken,
      expiresAt: new Date(res.expiresAtUtc).getTime(),
      email: email.trim().toLowerCase(),
      role: res.role,
    };
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(s));
    this.session.set(s);
  }

  logout(): void {
    sessionStorage.removeItem(STORAGE_KEY);
    this.session.set(null);
    this.router.navigate(['/login']);
  }

  private load(): Session | null {
    try {
      const raw = sessionStorage.getItem(STORAGE_KEY);
      const s = raw ? (JSON.parse(raw) as Session) : null;
      return s && s.expiresAt > Date.now() ? s : null;
    } catch {
      return null;
    }
  }
}
