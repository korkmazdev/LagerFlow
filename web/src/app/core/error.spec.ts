import { HttpErrorResponse } from '@angular/common/http';
import { errorMessage } from './error';

const http = (status: number, error: unknown = null) =>
  new HttpErrorResponse({ status, error, url: '/api/auth/login' });

describe('errorMessage', () => {
  beforeEach(() => {
    vi.spyOn(console, 'warn').mockImplementation(() => {});
    vi.spyOn(console, 'error').mockImplementation(() => {});
  });

  it('never shows a bare status code when the API is unreachable', () => {
    // what nginx sends while the api container restarts: an HTML page, not JSON
    const msg = errorMessage(http(502, '<html><h1>502 Bad Gateway</h1></html>'));

    expect(msg).toBe('Tjenesten er midlertidigt utilgængelig. Prøv igen om lidt.');
    expect(msg).not.toContain('502');
  });

  it('explains a network failure', () => {
    expect(errorMessage(http(0))).toContain('Ingen forbindelse');
  });

  it('translates known API messages to Danish', () => {
    const msg = errorMessage(http(401, { title: 'Authentication failed', detail: 'Invalid email or password.' }));
    expect(msg).toBe('Forkert e-mail eller adgangskode.');
  });

  it('fills values into translated messages', () => {
    const msg = errorMessage(http(400, { detail: 'Not enough stock for KB-01. Requested 5, available 2.' }));
    expect(msg).toBe('Der er kun 2 stk. af KB-01 på lager (du bestilte 5).');
  });

  it('does not leak server error details', () => {
    const msg = errorMessage(http(500, { detail: 'SqlException: Timeout expired at ...' }));
    expect(msg).not.toContain('SqlException');
  });

  it('joins validation errors', () => {
    const msg = errorMessage(http(400, { errors: { Password: ["'Password' must be at least 12 characters."] } }));
    expect(msg).toContain('12');
  });

  it('falls back to a message per status code', () => {
    expect(errorMessage(http(403))).toBe('Du har ikke adgang til at gøre dette.');
    expect(errorMessage(http(429))).toContain('For mange forsøg');
  });
});
