import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { AuthService } from './auth.service';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const token = auth.token;

  // only attach the token to our own API (relative urls), never to third parties
  const isOwnApi = req.url.startsWith('/api') || req.url.startsWith('/odata');
  const request = token && isOwnApi ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req;

  return next(request).pipe(
    catchError((err: HttpErrorResponse) => {
      // token expired or invalid -> back to login (but not for the login call itself)
      if (err.status === 401 && !req.url.includes('/api/auth/')) auth.logout();
      return throwError(() => err);
    }),
  );
};
