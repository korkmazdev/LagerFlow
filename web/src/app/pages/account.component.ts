import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { AuthResponse, Me, MfaSetup } from '../core/models';

@Component({
  selector: 'app-account',
  imports: [DatePipe, FormsModule, IconComponent],
  template: `
    <div class="page-head">
      <div>
        <h1>Min konto</h1>
        <p>Adgangskode og sessioner.</p>
      </div>
    </div>

    <div class="account-grid">
      <div class="card">
        <h2>Profil</h2>
        @if (me(); as m) {
          <dl class="kv">
            <dt>E-mail</dt><dd>{{ m.email }}</dd>
            <dt>Rolle</dt><dd><span class="badge" [attr.data-role]="m.role">{{ m.role }}</span></dd>
            <dt>Oprettet</dt><dd>{{ m.createdAtUtc | date: 'd. MMMM y' : undefined : 'da' }}</dd>
            <dt>Rettigheder</dt>
            <dd class="perm-list">
              @for (p of m.permissions; track p) { <code>{{ p }}</code> } @empty { <span class="muted">Kunde – egne ordrer</span> }
            </dd>
          </dl>
        }
      </div>

      <form class="card" (ngSubmit)="changePassword()">
        <h2>Skift adgangskode</h2>
        <label>Nuværende adgangskode
          <input name="current" type="password" autocomplete="current-password" [(ngModel)]="current" required />
        </label>
        <label>Ny adgangskode
          <input name="next" type="password" autocomplete="new-password" minlength="12" [(ngModel)]="next" required />
          <span class="hint">Mindst 12 tegn. Dine andre enheder bliver logget ud.</span>
        </label>
        @if (pwError()) { <p class="error"><app-icon name="alert" [size]="16" /> {{ pwError() }}</p> }
        @if (pwDone()) { <p class="success-msg"><app-icon name="check" [size]="16" /> Adgangskoden er ændret.</p> }
        <button [disabled]="busy() || !current || next.length < 12">Gem ny adgangskode</button>
      </form>

      <div class="card">
        <h2><app-icon name="shield" [size]="18" /> Totrinsbekræftelse (2FA)</h2>

        @if (recoveryCodes(); as codes) {
          <p class="success-msg"><app-icon name="check" [size]="16" /> Gem disse gendannelseskoder et sikkert sted.</p>
          <p class="muted">Hver kode virker én gang, hvis du mister din telefon. De vises kun nu.</p>
          <div class="recovery-codes">
            @for (c of codes; track c) { <code>{{ c }}</code> }
          </div>
          <div class="row-actions">
            <button class="ghost" (click)="copyCodes(codes)">{{ copied() ? 'Kopieret ✓' : 'Kopiér' }}</button>
            <button class="ghost" (click)="downloadCodes(codes)">Download .txt</button>
            <button (click)="recoveryCodes.set(null)">Jeg har gemt dem</button>
          </div>
        } @else if (setup(); as st) {
          <ol class="steps">
            <li>Scan QR-koden med Microsoft Authenticator, Google Authenticator eller lignende.</li>
            <li>Indtast den 6-cifrede kode, appen viser.</li>
          </ol>
          <img class="qr" [src]="st.qrCodeDataUri" alt="QR-kode til godkendelsesapp" width="180" height="180" />
          <details class="muted">
            <summary>Kan du ikke scanne? Indtast nøglen manuelt</summary>
            <code class="secret">{{ st.secret }}</code>
          </details>
          <form class="inline-form" (ngSubmit)="enableMfa()">
            <input name="code" class="otp" [(ngModel)]="code" inputmode="numeric" autocomplete="one-time-code" maxlength="7" placeholder="123 456" required />
            <button [disabled]="busy() || !code">Aktivér</button>
            <button type="button" class="ghost" (click)="setup.set(null)">Annullér</button>
          </form>
        } @else if (me()?.mfaEnabled) {
          <p><span class="badge" data-tone="ok">Slået til</span></p>
          <p class="muted">
            Du skal indtaste en kode fra din app, når du logger ind.
            {{ me()!.recoveryCodesLeft }} ubrugte gendannelseskoder tilbage.
          </p>
          <form class="inline-form" (ngSubmit)="$event.preventDefault()">
            <input name="mfaPassword" type="password" autocomplete="current-password" [(ngModel)]="mfaPassword" placeholder="Bekræft med adgangskode" />
            <button type="button" class="ghost" [disabled]="busy() || !mfaPassword" (click)="newCodes()">Nye koder</button>
            <button type="button" class="danger" [disabled]="busy() || !mfaPassword" (click)="disableMfa()">Slå fra</button>
          </form>
        } @else {
          <p class="muted">
            Beskyt kontoen med en kode fra din telefon ud over adgangskoden.
            Selv hvis adgangskoden lækker, kan ingen logge ind uden telefonen.
          </p>
          <button [disabled]="busy()" (click)="beginSetup()">Slå 2FA til</button>
        }
        @if (mfaError()) { <p class="error"><app-icon name="alert" [size]="16" /> {{ mfaError() }}</p> }
      </div>

      <div class="card">
        <h2>Sessioner</h2>
        <p class="muted">
          Du er logget ind på <b>{{ me()?.activeSessions ?? '…' }}</b>
          {{ me()?.activeSessions === 1 ? 'enhed' : 'enheder' }}.
          Har du glemt at logge ud et sted, eller mistænker du misbrug, så log ud overalt.
        </p>
        <button class="danger" [disabled]="busy()" (click)="logoutEverywhere()">
          <app-icon name="logout" [size]="16" /> Log ud på alle enheder
        </button>
      </div>
    </div>
  `,
})
export class AccountComponent implements OnInit {
  private http = inject(HttpClient);
  private auth = inject(AuthService);

  me = signal<Me | null>(null);
  busy = signal(false);
  pwError = signal('');
  pwDone = signal(false);
  current = '';
  next = '';

  setup = signal<MfaSetup | null>(null);
  recoveryCodes = signal<string[] | null>(null);
  mfaError = signal('');
  copied = signal(false);
  code = '';
  mfaPassword = '';

  ngOnInit() {
    this.http.get<Me>('/api/auth/me').subscribe(m => this.me.set(m));
  }

  changePassword() {
    this.busy.set(true);
    this.pwError.set('');
    this.pwDone.set(false);
    this.http.post<AuthResponse>('/api/auth/change-password', { currentPassword: this.current, newPassword: this.next }).subscribe({
      next: res => {
        // the server revoked all sessions and issued a fresh one for this tab
        this.auth.replace(res);
        this.current = this.next = '';
        this.pwDone.set(true);
        this.busy.set(false);
        this.ngOnInit();
      },
      error: e => {
        this.pwError.set(errorMessage(e));
        this.busy.set(false);
      },
    });
  }

  beginSetup() {
    this.mfaCall(this.http.post<MfaSetup>('/api/auth/mfa/setup', null), st => this.setup.set(st));
  }

  enableMfa() {
    this.mfaCall(this.http.post<{ recoveryCodes: string[] }>('/api/auth/mfa/enable', { code: this.code.trim() }), r => {
      this.setup.set(null); // drop the secret from memory
      this.code = '';
      this.recoveryCodes.set(r.recoveryCodes);
      this.ngOnInit();
    });
  }

  newCodes() {
    this.mfaCall(this.http.post<{ recoveryCodes: string[] }>('/api/auth/mfa/recovery-codes', { password: this.mfaPassword }), r => {
      this.mfaPassword = '';
      this.recoveryCodes.set(r.recoveryCodes);
      this.ngOnInit();
    });
  }

  disableMfa() {
    if (!confirm('Slå totrinsbekræftelse fra? Kontoen er så kun beskyttet af adgangskoden.')) return;
    this.mfaCall(this.http.post('/api/auth/mfa/disable', { password: this.mfaPassword }), () => {
      this.mfaPassword = '';
      this.ngOnInit();
    });
  }

  copyCodes(codes: string[]) {
    navigator.clipboard.writeText(codes.join('\n')).then(() => this.copied.set(true));
  }

  downloadCodes(codes: string[]) {
    const text = `LagerFlow gendannelseskoder for ${this.me()?.email}\nHver kode kan bruges én gang.\n\n${codes.join('\n')}\n`;
    const url = URL.createObjectURL(new Blob([text], { type: 'text/plain' }));
    const a = Object.assign(document.createElement('a'), { href: url, download: 'lagerflow-recovery-codes.txt' });
    a.click();
    URL.revokeObjectURL(url);
  }

  private mfaCall<T>(call: Observable<T>, done: (r: T) => void) {
    this.busy.set(true);
    this.mfaError.set('');
    this.copied.set(false);
    call.subscribe({
      next: r => {
        done(r);
        this.busy.set(false);
      },
      error: e => {
        this.mfaError.set(errorMessage(e));
        this.busy.set(false);
      },
    });
  }

  logoutEverywhere() {
    if (!confirm('Log ud på alle enheder, også denne?')) return;
    this.busy.set(true);
    this.http.post('/api/auth/logout-all', null).subscribe({
      next: () => this.auth.clear(),
      error: () => this.busy.set(false),
    });
  }
}
