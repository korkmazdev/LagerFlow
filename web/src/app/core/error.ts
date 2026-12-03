import { HttpErrorResponse } from '@angular/common/http';
import { ProblemDetails } from './models';

export function errorMessage(err: unknown): string {
  if (err instanceof HttpErrorResponse) {
    if (err.status === 0) return 'API er ikke tilgængelig.';
    if (err.status === 429) return 'For mange forsøg. Vent lidt og prøv igen.';
    const p = err.error as ProblemDetails | null;
    if (p?.errors) return Object.values(p.errors).flat().join(' ');
    return p?.detail ?? p?.title ?? `Fejl (${err.status})`;
  }
  return 'Ukendt fejl.';
}
