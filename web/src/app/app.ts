import { Component, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth.service';
import { IconComponent } from './core/icon.component';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, IconComponent],
  template: `
    @if (auth.isLoggedIn()) {
      <div class="shell">
        <aside class="sidebar">
          <div class="brand">
            <span class="logo"><app-icon name="layers" [size]="20" /></span>
            LagerFlow
          </div>

          <nav>
            @if (auth.can('dashboard.view')) {
              <a routerLink="/overview" routerLinkActive="active"><app-icon name="grid" /> Oversigt</a>
            }
            @if (!auth.isStaff()) {
              <a routerLink="/orders/new" routerLinkActive="active"><app-icon name="bag" /> Butik</a>
            }
            @if (auth.isStaff()) {
              <a routerLink="/products" routerLinkActive="active"><app-icon name="box" /> Produkter</a>
            }
            <a routerLink="/orders" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }"><app-icon name="cart" /> Ordrer</a>
            @if (auth.can('integration.manage')) {
              <a routerLink="/integration" routerLinkActive="active"><app-icon name="plug" /> Integration</a>
            }
            @if (auth.can('users.manage')) {
              <span class="nav-section">Administration</span>
              <a routerLink="/users" routerLinkActive="active"><app-icon name="users" /> Brugere</a>
              <a routerLink="/security-log" routerLinkActive="active"><app-icon name="shield" /> Sikkerhedslog</a>
            }
          </nav>

          <div class="me">
            <span class="avatar">{{ initials() }}</span>
            <a class="who" routerLink="/account" title="Min konto">
              <span class="email" [title]="auth.email()">{{ auth.email() }}</span>
              <span class="role">{{ roleLabel[auth.role()] ?? auth.role() }}</span>
            </a>
            <button class="icon-btn" title="Log ud" (click)="auth.logout()"><app-icon name="logout" /></button>
          </div>
        </aside>

        <main class="content"><router-outlet /></main>
      </div>
    } @else {
      <router-outlet />
    }
  `,
})
export class App {
  protected auth = inject(AuthService);
  protected roleLabel: Record<string, string> = { Admin: 'Administrator', Warehouse: 'Lagermedarbejder', User: 'Bruger' };
  protected initials = computed(() => this.auth.email().slice(0, 2).toUpperCase());
}
