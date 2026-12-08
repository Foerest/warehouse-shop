import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, throwError } from 'rxjs';
import { AuthService } from './auth.service';

/**
 * Adds the anti-forgery header the BFF requires on every /api and /bff call. Only same-origin, relative
 * URLs get it: the header (like the session cookie) is meant for our BFF and nobody else.
 * No Authorization header is added anywhere: the BFF attaches the access token server-side.
 */
export const bffInterceptor: HttpInterceptorFn = (request, next) => {
  const isApi = request.url.startsWith('/api/');
  if (!isApi && !request.url.startsWith('/bff/')) {
    return next(request);
  }

  const auth = inject(AuthService);
  return next(request.clone({ setHeaders: { 'X-CSRF': '1' } })).pipe(
    catchError((error: unknown) => {
      if (isApi && error instanceof HttpErrorResponse && error.status === 401) {
        auth.sessionEnded();
      }
      return throwError(() => error);
    }),
  );
};
