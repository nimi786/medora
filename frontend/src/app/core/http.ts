import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

/**
 * - 401 on a protected call → the session ended (expired, password reset elsewhere, or account deactivated):
 *   clear local state and return to the login page.
 * - 400 "antiforgery" → the XSRF token is stale (e.g. after the session changed): fetch a new one and retry once.
 */
export const apiInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  return next(req).pipe(
    catchError((err: HttpErrorResponse) => {
      if (err.status === 400 && err.error?.code === 'antiforgery' && !req.headers.has('X-Medora-Retry')) {
        return from(auth.refreshAntiforgery()).pipe(switchMap(() => next(req.clone({ setHeaders: { 'X-Medora-Retry': '1' } }))));
      }
      const authCall = req.url.startsWith('/api/auth/');
      if (err.status === 401 && !authCall && auth.isSignedIn()) {
        auth.clear();
        void router.navigate(['/login'], { queryParams: { expired: 1 } });
      }
      return throwError(() => err);
    }),
  );
};

/** Turns an API ProblemDetails / ValidationProblem response into one readable sentence. */
export function problemMessage(err: unknown, fallback = 'Something went wrong. Please try again.'): string {
  if (!(err instanceof HttpErrorResponse)) return fallback;
  if (err.status === 0) return 'The server could not be reached. Is the API running?';
  if (err.status === 429) return 'Too many attempts. Please wait a minute and try again.';
  const body = err.error;
  if (body?.errors && typeof body.errors === 'object') {
    const msgs = Object.values(body.errors as Record<string, string[]>).flat();
    if (msgs.length) return msgs.join(' ');
  }
  return body?.title ?? body?.message ?? fallback;
}
