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
        @if (challenge()) {
          <form (ngSubmit)="verify()">
            <h1>Totrinsbekræftelse</h1>
            <p class="lead">
              @if (useRecovery()) { Indtast en af dine gendannelseskoder. }
              @else { Indtast den 6-cifrede kode fra din godkendelsesapp. }
            </p>

            @if (error()) {
              <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p>
            }

            <label>
              {{ useRecovery() ? 'Gendannelseskode' : 'Kode' }}
              @if (useRecovery()) {
                <input name="code" [(ngModel)]="code" required autocomplete="off" placeholder="ABCDE-FGHJK" maxlength="20" />
              } @else {
                <input name="code" class="otp" [(ngModel)]="code" required inputmode="numeric" autocomplete="one-time-code"
                       pattern="[0-9 ]*" maxlength="7" placeholder="123 456" />
              }
            </label>

            <button type="submit" [disabled]="busy() || !code">{{ busy() ? 'Bekræfter…' : 'Bekræft' }}</button>
            <p class="switch">
              <a href="" (click)="$event.preventDefault(); useRecovery.set(!useRecovery()); code = ''">
                {{ useRecovery() ? 'Brug kode fra app' : 'Mistet din telefon? Brug en gendannelseskode' }}
              </a>
              · <a href="" (click)="$event.preventDefault(); reset()">Tilbage</a>
            </p>
          </form>
        } @else {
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
        }
      </div>
    </div>
  `,
})
export class LoginComponent {
  private auth = inject(AuthService);
  private router = inject(Router);

  email = '';
  password = '';
  code = '';
  challenge = signal<string | null>(null);
  useRecovery = signal(false);
  busy = signal(false);
  error = signal('');

  submit() {
    this.busy.set(true);
    this.error.set('');
    this.auth.login(this.email, this.password).subscribe({
      next: res => {
        if ('mfaRequired' in res) {
          this.password = ''; // not needed any more, don't keep it around
          this.challenge.set(res.challengeToken);
          this.busy.set(false);
        } else {
          this.router.navigateByUrl('/');
        }
      },
      error: err => {
        this.error.set(errorMessage(err));
        this.busy.set(false);
      },
    });
  }

  verify() {
    this.busy.set(true);
    this.error.set('');
    this.auth.verifyMfa(this.challenge()!, this.code.trim()).subscribe({
      next: () => this.router.navigateByUrl('/'),
      error: err => {
        this.error.set(errorMessage(err));
        this.code = '';
        this.busy.set(false);
      },
    });
  }

  reset() {
    this.challenge.set(null);
    this.useRecovery.set(false);
    this.code = '';
    this.error.set('');
  }
}
