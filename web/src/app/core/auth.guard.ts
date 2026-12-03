import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

// Guards are UX only - the API enforces the real authorization.

export const authGuard: CanActivateFn = () =>
  inject(AuthService).isLoggedIn() ? true : inject(Router).createUrlTree(['/login']);

export const adminGuard: CanActivateFn = () =>
  inject(AuthService).isAdmin() ? true : inject(Router).createUrlTree(['/orders']);

/** Where "/" should go: admins land on the overview, customers on the shop. */
export const homeRedirect = () => (inject(AuthService).isAdmin() ? '/overview' : '/orders/new');
