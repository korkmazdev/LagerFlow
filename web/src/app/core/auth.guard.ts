import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';
import { Permission } from './models';

// Guards are UX only - the API enforces the real authorization.

export const authGuard: CanActivateFn = () =>
  inject(AuthService).isLoggedIn() ? true : inject(Router).createUrlTree(['/login']);

/** Route guard that requires one permission, e.g. canActivate: [requires('users.manage')]. */
export const requires = (permission: Permission): CanActivateFn => () =>
  inject(AuthService).can(permission) ? true : inject(Router).createUrlTree(['/']);

/** Where "/" should go: staff land on the overview, customers on the shop. */
export const homeRedirect = () => (inject(AuthService).isStaff() ? '/overview' : '/orders/new');
