import { HttpErrorResponse } from '@angular/common/http';
import { ProblemDetails } from './models';

// The API answers in English (it is also used by other clients, Swagger etc.), the UI is Danish.
// Known messages are translated here; anything else falls back to a message per status code.
const KNOWN: Record<string, string> = {
  'Invalid email or password.': 'Forkert e-mail eller adgangskode.',
  'Account is temporarily locked. Try again later.': 'Kontoen er midlertidigt låst efter for mange forsøg. Prøv igen om 15 minutter.',
  'This account has been disabled. Contact an administrator.': 'Kontoen er spærret. Kontakt en administrator.',
  'Could not register with these details.': 'Kontoen kunne ikke oprettes med disse oplysninger.',
  'Your session has expired. Please sign in again.': 'Din session er udløbet. Log ind igen.',
  'The sign-in took too long. Please start again.': 'Login tog for lang tid. Start forfra.',
  'The code is not valid.': 'Koden er ikke gyldig.',
  'The code is not valid. Check that the time on your phone is correct.': 'Koden er ikke gyldig. Tjek at tiden på din telefon er korrekt.',
  'The current password is not correct.': 'Den nuværende adgangskode er forkert.',
  'The password is not correct.': 'Adgangskoden er forkert.',
  'The new password must be different from the current one.': 'Den nye adgangskode skal være forskellig fra den nuværende.',
  'Two-factor authentication is already enabled.': 'Totrinsbekræftelse er allerede slået til.',
  'Two-factor authentication is not enabled.': 'Totrinsbekræftelse er ikke slået til.',
  'Start the two-factor setup first.': 'Start opsætningen af totrinsbekræftelse først.',
  'Stock was updated by another request. Please try again.': 'Lageret blev ændret samtidig af en anden. Prøv igen.',
  'Only pending orders can be changed.': 'Kun afventende ordrer kan ændres.',
  'Only confirmed orders can be shipped.': 'Kun bekræftede ordrer kan sendes.',
  'Cannot confirm an empty order.': 'En tom ordre kan ikke bekræftes.',
  'An order needs at least one line.': 'En ordre skal have mindst én vare.',
  'Restock quantity must be positive.': 'Antallet skal være større end 0.',
  'Quantity must be positive.': 'Antallet skal være større end 0.',
  'Price cannot be negative.': 'Prisen kan ikke være negativ.',
  'Location must look like A-03-2 (aisle-rack-shelf).': 'Placeringen skal skrives som A-03-2 (gang-reol-hylde).',
  'Reorder point cannot be negative.': 'Genbestillingspunktet kan ikke være negativt.',
  'Unknown category.': 'Ukendt kategori.',
};

// messages with values in them
const PATTERNS: [RegExp, (m: RegExpMatchArray) => string][] = [
  [/^Not enough stock for (\S+)\. Requested (\d+), available (\d+)\.$/, m => `Der er kun ${m[3]} stk. af ${m[1]} på lager (du bestilte ${m[2]}).`],
  [/^Unknown SKU\(s\): (.+)$/, m => `Ukendt vare: ${m[1]}.`],
  [/^Cannot (?:confirm|cancel) an order that is (\w+)\.$/, () => 'Ordren kan ikke ændres i sin nuværende status.'],
  [/^You can't .+\. Ask another administrator\.$/, () => 'Det kan du ikke gøre på din egen konto. Bed en anden administrator.'],
];

function byStatus(status: number): string {
  if (status === 0) return 'Ingen forbindelse. Tjek din internetforbindelse og prøv igen.';
  if (status === 401) return 'Din session er udløbet. Log ind igen.';
  if (status === 403) return 'Du har ikke adgang til at gøre dette.';
  if (status === 404) return 'Det, du leder efter, findes ikke (længere).';
  if (status === 409) return 'Data blev ændret i mellemtiden. Opdater siden og prøv igen.';
  if (status === 413) return 'Forespørgslen er for stor.';
  if (status === 429) return 'For mange forsøg. Vent et øjeblik og prøv igen.';
  // 502/503/504: nginx can't reach the API (restarting, deploying) - temporary, so say so
  if (status === 502 || status === 503 || status === 504) return 'Tjenesten er midlertidigt utilgængelig. Prøv igen om lidt.';
  if (status >= 500) return 'Der skete en fejl hos os. Prøv igen, og kontakt support hvis det fortsætter.';
  return 'Noget gik galt. Prøv igen.';
}

function translate(message: string): string | null {
  if (KNOWN[message]) return KNOWN[message];
  for (const [pattern, format] of PATTERNS) {
    const m = message.match(pattern);
    if (m) return format(m);
  }
  return null;
}

/**
 * A message that makes sense to the user - never a bare "Fejl (502)".
 * The technical details still go to the console for whoever debugs it.
 */
export function errorMessage(err: unknown): string {
  if (!(err instanceof HttpErrorResponse)) {
    console.error(err);
    return 'Noget gik galt. Prøv igen.';
  }

  console.warn(`HTTP ${err.status} ${err.url ?? ''}`, err.error);

  // Server errors: whatever the body says is not meant for users (and may be an HTML page from a proxy).
  if (err.status === 0 || err.status >= 500) return byStatus(err.status);

  const problem = typeof err.error === 'object' && err.error !== null ? (err.error as ProblemDetails) : null;

  // validation errors: one message per field, translated where we know them
  if (problem?.errors) {
    return Object.values(problem.errors).flat().map(m => translate(m) ?? m).join(' ');
  }

  if (problem?.detail) {
    // A business rule message we haven't translated is still more useful than a generic one.
    return translate(problem.detail) ?? (err.status === 400 || err.status === 409 ? problem.detail : byStatus(err.status));
  }

  return byStatus(err.status);
}
