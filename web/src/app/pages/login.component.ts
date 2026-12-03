import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/error';

@Component({
  selector: 'app-login',
  imports: [FormsModule],
  template: `
    <form class="card login" (ngSubmit)="submit()">
      <h1>LagerFlow</h1>
      <label>
        E-mail
        <input name="email" type="email" [(ngModel)]="email" required autocomplete="username" />
      </label>
      <label>
        Adgangskode
        <input name="password" type="password" [(ngModel)]="password" required autocomplete="current-password" />
      </label>
      @if (error()) {
        <p class="error">{{ error() }}</p>
      }
      <button type="submit" [disabled]="busy()">{{ busy() ? 'Logger ind…' : 'Log ind' }}</button>
    </form>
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
