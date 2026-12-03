import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    @if (auth.isLoggedIn()) {
      <header>
        <strong>LagerFlow</strong>
        <nav>
          <a routerLink="/products" routerLinkActive="active">Produkter</a>
          <a routerLink="/orders" routerLinkActive="active">Ordrer</a>
        </nav>
        <span class="user">{{ auth.email() }} ({{ auth.role() }})</span>
        <button class="secondary" (click)="auth.logout()">Log ud</button>
      </header>
    }
    <main><router-outlet /></main>
  `,
})
export class App {
  protected auth = inject(AuthService);
}
