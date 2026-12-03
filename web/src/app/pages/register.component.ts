import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/error';

@Component({
  selector: 'app-register',
  imports: [FormsModule, RouterLink],
  template: `
    <form class="card login" (ngSubmit)="submit()">
      <h1>Opret konto</h1>
      <label>
        E-mail
        <input name="email" type="email" [(ngModel)]="email" required autocomplete="email" />
      </label>
      <label>
        Adgangskode
        <!-- same rule as the API (min 12 chars); the API is still the one that enforces it -->
        <input name="password" type="password" [(ngModel)]="password" required minlength="12" autocomplete="new-password" />
        <small class="muted">Mindst 12 tegn.</small>
      </label>
      <label>
        Gentag adgangskode
        <input name="confirm" type="password" [(ngModel)]="confirm" required autocomplete="new-password" />
      </label>
      @if (error()) {
        <p class="error">{{ error() }}</p>
      }
      <button type="submit" [disabled]="busy()">{{ busy() ? 'Opretter…' : 'Opret konto' }}</button>
      <p class="muted">Har du allerede en konto? <a routerLink="/login">Log ind</a></p>
    </form>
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
