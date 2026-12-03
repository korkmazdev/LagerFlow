import { DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { Observable } from 'rxjs';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { AppUser, PagedResult, Role } from '../core/models';

@Component({
  selector: 'app-users',
  imports: [DatePipe, FormsModule, IconComponent],
  template: `
    <div class="page-head">
      <div>
        <h1>Brugere</h1>
        <p>Roller, adgang og aktive sessioner.</p>
      </div>
      <div class="tools">
        <div class="search">
          <app-icon name="search" [size]="16" />
          <input placeholder="Søg på e-mail" [(ngModel)]="search" (ngModelChange)="load()" />
        </div>
      </div>
    </div>

    <div class="info-box">
      <app-icon name="shield" />
      <div>
        <b>Lagermedarbejder</b> kan fylde lager op og behandle ordrer, men ikke ændre sortiment, integration eller brugere.
        Ændres en rolle, eller spærres en bruger, logges vedkommende ud på alle enheder med det samme.
      </div>
    </div>

    @if (error()) { <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p> }

    <div class="card">
      <table>
        <thead>
          <tr><th>Bruger</th><th>Rolle</th><th>Status</th><th>2FA</th><th>Sidst logget ind</th><th class="num">Sessioner</th><th></th></tr>
        </thead>
        <tbody>
          @for (u of users(); track u.id) {
            <tr>
              <td>
                <div class="cell-main">{{ u.email }} @if (u.email === auth.email()) { <span class="muted">(dig)</span> }</div>
                <div class="cell-sub">Oprettet {{ u.createdAtUtc | date: 'd. MMM y' : undefined : 'da' }}</div>
              </td>
              <td>
                @if (u.email === auth.email()) {
                  <span class="badge" [attr.data-role]="u.role">{{ roleLabel[u.role] }}</span>
                } @else {
                  <select class="inline" [ngModel]="u.role" (ngModelChange)="changeRole(u, $event)" [disabled]="busy() === u.id">
                    @for (r of roles; track r) { <option [value]="r">{{ roleLabel[r] }}</option> }
                  </select>
                }
              </td>
              <td>
                @if (u.isDisabled) { <span class="badge" data-tone="bad">Spærret</span> }
                @else if (u.isLockedOut) { <span class="badge" data-tone="warn">Midlertidigt låst</span> }
                @else { <span class="badge" data-tone="ok">Aktiv</span> }
              </td>
              <td>
                @if (u.mfaEnabled) { <span class="badge" data-tone="ok">Til</span> }
                @else { <span class="badge" data-tone="info">Fra</span> }
              </td>
              <td>{{ u.lastLoginAtUtc ? (u.lastLoginAtUtc | date: 'd. MMM, HH:mm' : undefined : 'da') : '–' }}</td>
              <td class="num">{{ u.activeSessions }}</td>
              <td class="actions">
                @if (u.email !== auth.email()) {
                  @if (u.mfaEnabled) {
                    <button class="sm ghost" title="Til brugere der har mistet deres telefon" [disabled]="busy() === u.id" (click)="resetMfa(u)">Nulstil 2FA</button>
                  }
                  @if (u.isDisabled) {
                    <button class="sm" [disabled]="busy() === u.id" (click)="toggle(u)">Genaktivér</button>
                  } @else {
                    <button class="sm danger" [disabled]="busy() === u.id" (click)="toggle(u)">Spær</button>
                  }
                }
              </td>
            </tr>
          } @empty {
            <tr><td colspan="7" class="empty">Ingen brugere fundet.</td></tr>
          }
        </tbody>
      </table>
    </div>
  `,
})
export class UsersComponent implements OnInit {
  private http = inject(HttpClient);
  protected auth = inject(AuthService);

  protected roles: Role[] = ['Admin', 'Warehouse', 'User'];
  protected roleLabel: Record<Role, string> = { Admin: 'Administrator', Warehouse: 'Lagermedarbejder', User: 'Bruger' };

  search = '';
  users = signal<AppUser[]>([]);
  busy = signal<string | null>(null);
  error = signal('');

  ngOnInit() {
    this.load();
  }

  load() {
    const params = new HttpParams().set('search', this.search).set('pageSize', 100);
    this.http.get<PagedResult<AppUser>>('/api/users', { params }).subscribe({
      next: r => this.users.set(r.items),
      error: e => this.error.set(errorMessage(e)),
    });
  }

  changeRole(u: AppUser, role: Role) {
    if (!confirm(`Skift ${u.email} til ${this.roleLabel[role]}? Brugeren logges ud.`)) {
      this.load(); // put the select back
      return;
    }
    this.run(u, this.http.put<AppUser>(`/api/users/${u.id}/role`, { role }));
  }

  toggle(u: AppUser) {
    if (!u.isDisabled && !confirm(`Spær ${u.email}? Alle sessioner afsluttes.`)) return;
    this.run(u, this.http.post<AppUser>(`/api/users/${u.id}/${u.isDisabled ? 'enable' : 'disable'}`, null));
  }

  resetMfa(u: AppUser) {
    if (!confirm(`Nulstil 2FA for ${u.email}? Brugeren logges ud og kan derefter logge ind med kun adgangskoden.`)) return;
    this.run(u, this.http.post<AppUser>(`/api/users/${u.id}/reset-mfa`, null));
  }

  private run(u: AppUser, call: Observable<AppUser>) {
    this.busy.set(u.id);
    this.error.set('');
    call.subscribe({
      next: updated => {
        this.users.update(list => list.map(x => (x.id === updated.id ? updated : x)));
        this.busy.set(null);
      },
      error: e => {
        this.error.set(errorMessage(e));
        this.busy.set(null);
        this.load();
      },
    });
  }
}
