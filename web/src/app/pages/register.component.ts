import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { AuthHeroComponent } from './auth-hero.component';

@Component({
  selector: 'app-register',
  imports: [FormsModule, RouterLink, AuthHeroComponent, IconComponent],
  template: `
    <div class="auth">
      <app-auth-hero />

      <div class="auth-form">
        <form (ngSubmit)="submit()">
          <h1>Opret konto</h1>
          <p class="lead">Det tager under et minut.</p>

          @if (error()) {
            <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p>
          }

          <label>
            E-mail
            <input name="email" type="email" [(ngModel)]="email" required autocomplete="email" placeholder="dig@firma.dk" />
          </label>
          <label>
            Adgangskode
            <!-- same rule as the API (min 12 chars); the API is still the one that enforces it -->
            <input name="password" type="password" [(ngModel)]="password" required minlength="12" autocomplete="new-password" />
            <span class="hint">Mindst 12 tegn. En sætning er nemmere at huske end et kodeord.</span>
          </label>
          <label>
            Gentag adgangskode
            <input name="confirm" type="password" [(ngModel)]="confirm" required autocomplete="new-password" />
          </label>

          <button type="submit" [disabled]="busy()">{{ busy() ? 'Opretter…' : 'Opret konto' }}</button>
          <p class="switch">Har du allerede en konto? <a routerLink="/login">Log ind</a></p>
        </form>
      </div>
    </div>
  `,
})
export class RegisterComponent {
  private auth = inject(AuthService);
  private router = inject(Router);

  email = '';
  password = '';
  confirm = '';
  busy = signal(false);
  error = signal('');

  submit() {
    if (this.password.length < 12) return this.error.set('Adgangskoden skal være mindst 12 tegn.');
    if (this.password !== this.confirm) return this.error.set('Adgangskoderne er ikke ens.');

    this.busy.set(true);
    this.error.set('');
    this.auth.register(this.email, this.password).subscribe({
      next: () => this.router.navigate(['/products']),
      error: err => {
        this.error.set(errorMessage(err));
        this.busy.set(false);
      },
    });
  }
}
