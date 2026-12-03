import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { AuthResponse, Me } from '../core/models';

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

  logoutEverywhere() {
    if (!confirm('Log ud på alle enheder, også denne?')) return;
    this.busy.set(true);
    this.http.post('/api/auth/logout-all', null).subscribe({
      next: () => this.auth.clear(),
      error: () => this.busy.set(false),
    });
  }
}
