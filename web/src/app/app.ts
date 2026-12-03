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
            <a routerLink="/products" routerLinkActive="active"><app-icon name="box" /> Produkter</a>
            <a routerLink="/orders" routerLinkActive="active"><app-icon name="cart" /> Ordrer</a>
          </nav>

          <div class="me">
            <span class="avatar">{{ initials() }}</span>
            <div class="who">
              <span class="email" [title]="auth.email()">{{ auth.email() }}</span>
              <span class="role">{{ auth.isAdmin() ? 'Administrator' : 'Bruger' }}</span>
            </div>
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
  protected initials = computed(() => this.auth.email().slice(0, 2).toUpperCase());
}
