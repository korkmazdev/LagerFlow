import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { AuthHeroComponent } from './auth-hero.component';

@Component({
  selector: 'app-login',
  imports: [FormsModule, RouterLink, AuthHeroComponent, IconComponent],
  template: `
    <div class="auth">
      <app-auth-hero />

      <div class="auth-form">
        <form (ngSubmit)="submit()">
          <h1>Velkommen tilbage</h1>
          <p class="lead">Log ind for at fortsætte.</p>

          @if (error()) {
            <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p>
          }

          <label>
            E-mail
            <input name="email" type="email" [(ngModel)]="email" required autocomplete="username" placeholder="dig@firma.dk" />
          </label>
          <label>
            Adgangskode
            <input name="password" type="password" [(ngModel)]="password" required autocomplete="current-password" placeholder="••••••••••••" />
          </label>

          <button type="submit" [disabled]="busy()">{{ busy() ? 'Logger ind…' : 'Log ind' }}</button>
          <p class="switch">Ny bruger? <a routerLink="/register">Opret en konto</a></p>
        </form>
      </div>
    </div>
  `,
})
export class LoginComponent {
  private auth = inject(AuthService);
  private router = inject(Router);

  email = '';
  password = '';
  busy = signal(false);
  error = signal('');

  submit() {
    this.busy.set(true);
    this.error.set('');
    this.auth.login(this.email, this.password).subscribe({
      next: () => this.router.navigate(['/products']),
      error: err => {
        this.error.set(errorMessage(err));
        this.busy.set(false);
      },
    });
  }
}
