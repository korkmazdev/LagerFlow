import { DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { SecurityEvent } from '../core/models';

// Danish labels + how loud each event should look in the list.
const EVENTS: Record<string, { label: string; tone: 'ok' | 'warn' | 'bad' | 'info' }> = {
  LoginSucceeded: { label: 'Login', tone: 'ok' },
  LoginFailed: { label: 'Forkert login', tone: 'warn' },
  AccountLockedOut: { label: 'Konto låst', tone: 'bad' },
  LoginBlocked: { label: 'Login blokeret', tone: 'bad' },
  Registered: { label: 'Oprettet', tone: 'info' },
  LoggedOut: { label: 'Logget ud', tone: 'info' },
  LoggedOutEverywhere: { label: 'Logget ud alle steder', tone: 'info' },
  PasswordChanged: { label: 'Adgangskode ændret', tone: 'info' },
  RefreshTokenReuse: { label: 'Token genbrugt', tone: 'bad' },
  RoleChanged: { label: 'Rolle ændret', tone: 'warn' },
  UserDisabled: { label: 'Bruger spærret', tone: 'bad' },
  UserEnabled: { label: 'Bruger genaktiveret', tone: 'ok' },
  MfaEnabled: { label: '2FA slået til', tone: 'ok' },
  MfaDisabled: { label: '2FA slået fra', tone: 'warn' },
  MfaFailed: { label: 'Forkert 2FA-kode', tone: 'warn' },
  RecoveryCodeUsed: { label: 'Gendannelseskode brugt', tone: 'warn' },
  MfaReset: { label: '2FA nulstillet', tone: 'bad' },
};

@Component({
  selector: 'app-security-log',
  imports: [DatePipe, FormsModule, IconComponent],
  template: `
    <div class="page-head">
      <div>
        <h1>Sikkerhedslog</h1>
        <p>Logins, låste konti, rolleskift og mistænkelig token-brug.</p>
      </div>
      <div class="tools filters">
        <select [(ngModel)]="type" (ngModelChange)="load()">
          <option value="">Alle hændelser</option>
          @for (t of types; track t) { <option [value]="t">{{ events[t].label }}</option> }
        </select>
        <div class="search">
          <app-icon name="search" [size]="16" />
          <input placeholder="Filtrér på e-mail" [(ngModel)]="email" (ngModelChange)="load()" />
        </div>
        <button class="ghost" (click)="load()"><app-icon name="refresh" [size]="16" /></button>
      </div>
    </div>

    @if (error()) { <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p> }

    <div class="card">
      <table>
        <thead><tr><th>Tidspunkt</th><th>Hændelse</th><th>Bruger</th><th>Udført af</th><th>IP</th><th>Detaljer</th></tr></thead>
        <tbody>
          @for (e of rows(); track e.id) {
            <tr>
              <td class="muted">{{ e.createdAtUtc | date: 'd. MMM, HH:mm:ss' : undefined : 'da' }}</td>
              <td><span class="badge" [attr.data-tone]="events[e.type]?.tone ?? 'info'">{{ events[e.type]?.label ?? e.type }}</span></td>
              <td>{{ e.email ?? '–' }}</td>
              <td class="muted">{{ e.actor ?? '–' }}</td>
              <td><span class="sku">{{ e.ipAddress ?? '–' }}</span></td>
              <td class="muted">{{ e.details }}</td>
            </tr>
          } @empty {
            <tr><td colspan="6" class="empty">Ingen hændelser.</td></tr>
          }
        </tbody>
      </table>
    </div>
  `,
})
export class SecurityLogComponent implements OnInit {
  private http = inject(HttpClient);

  protected events = EVENTS;
  protected types = Object.keys(EVENTS);

  type = '';
  email = '';
  rows = signal<SecurityEvent[]>([]);
  error = signal('');

  ngOnInit() {
    this.load();
  }

  load() {
    let params = new HttpParams().set('take', 200);
    if (this.type) params = params.set('type', this.type);
    if (this.email.trim()) params = params.set('email', this.email.trim());
    this.http.get<SecurityEvent[]>('/api/security-events', { params }).subscribe({
      next: r => this.rows.set(r),
      error: e => this.error.set(errorMessage(e)),
    });
  }
}
