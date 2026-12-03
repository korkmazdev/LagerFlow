import { HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

export const authInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);

  // only attach the token to our own API (relative urls), never to third parties
  const withToken = (r: HttpRequest<unknown>) => {
    const isOwnApi = r.url.startsWith('/api') || r.url.startsWith('/odata');
    return auth.token && isOwnApi ? r.clone({ setHeaders: { Authorization: `Bearer ${auth.token}` } }) : r;
  };

  return next(withToken(req)).pipe(
    catchError((err: HttpErrorResponse) => {
      // the auth endpoints answer 401 for wrong passwords etc. - don't loop on those
      if (err.status !== 401 || req.url.startsWith('/api/auth/')) return throwError(() => err);

      // access token expired (they only live 15 min): refresh once and retry
      return auth.refresh().pipe(
        switchMap(ok => {
          if (ok) return next(withToken(req));
          auth.clear();
          return throwError(() => err);
        }),
      );
    }),
  );
};
