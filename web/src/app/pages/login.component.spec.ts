import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { LoginComponent } from './login.component';

describe('LoginComponent', () => {
  let backend: HttpTestingController;

  beforeEach(() => {
    vi.spyOn(console, 'warn').mockImplementation(() => {});
    TestBed.configureTestingModule({
      imports: [LoginComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    backend = TestBed.inject(HttpTestingController);
  });

  async function submitPassword() {
    const fixture = TestBed.createComponent(LoginComponent);
    const login = fixture.componentInstance;
    login.email = 'a@test.dk';
    login.password = 'a-long-password';
    login.submit();
    return { fixture, login };
  }

  it('asks for the 2FA code when the API requires it, and forgets the password', async () => {
    const { fixture, login } = await submitPassword();
    backend.expectOne('/api/auth/login').flush({ mfaRequired: true, challengeToken: 'challenge' });
    await fixture.whenStable();

    const page: HTMLElement = fixture.nativeElement;
    expect(page.querySelector('h1')?.textContent).toContain('Totrinsbekræftelse');
    expect(page.querySelector('input[autocomplete="one-time-code"]')).not.toBeNull();
    expect(login.password).toBe('');
  });

  it('sends the challenge with the code and goes to the app', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    const { login } = await submitPassword();
    backend.expectOne('/api/auth/login').flush({ mfaRequired: true, challengeToken: 'challenge' });

    login.code = '123 456';
    login.verify();

    const verify = backend.expectOne('/api/auth/mfa/verify');
    expect(verify.request.body).toEqual({ challengeToken: 'challenge', code: '123 456' });
    verify.flush({ accessToken: 't', expiresAtUtc: '', email: 'a@test.dk', role: 'User', permissions: [] });

    expect(navigate).toHaveBeenCalledWith('/');
  });

  it('shows the API error on a wrong password', async () => {
    const { fixture } = await submitPassword();
    backend.expectOne('/api/auth/login').flush({ title: 'Authentication failed', detail: 'Invalid email or password.' },
      { status: 401, statusText: 'Unauthorized' });
    await fixture.whenStable();

    // the API's English message is shown in Danish
    expect((fixture.nativeElement as HTMLElement).querySelector('.error')?.textContent).toContain('Forkert e-mail eller adgangskode.');
  });
});
