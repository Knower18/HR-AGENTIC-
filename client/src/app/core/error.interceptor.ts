import { HttpContext, HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { catchError, throwError } from 'rxjs';
import { problemMessage } from './utils/problem.util';

/**
 * Components that render API errors inline (e.g. the leave-request dialog showing a 422 detail)
 * set this token so the global snackbar stays quiet:
 *   http.post(url, body, { context: skipErrorSnackbar() })
 */
export const SKIP_ERROR_SNACKBAR = new HttpContextToken<boolean>(() => false);

export function skipErrorSnackbar(context = new HttpContext()): HttpContext {
  return context.set(SKIP_ERROR_SNACKBAR, true);
}

/**
 * Surfaces RFC 9457 ProblemDetails (and generic HTTP failures) in a MatSnackBar, then rethrows
 * so callers can still react (loading flags, error states). 401 is owned by the auth interceptor.
 */
export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const snackBar = inject(MatSnackBar);

  return next(req).pipe(
    catchError((err: unknown) => {
      const skip = req.context.get(SKIP_ERROR_SNACKBAR);
      if (!skip && err instanceof HttpErrorResponse && err.status !== 401) {
        snackBar.open(problemMessage(err), 'Dismiss', {
          duration: 6000,
          panelClass: 'snack-error',
          horizontalPosition: 'end',
          verticalPosition: 'top',
        });
      }
      return throwError(() => err);
    }),
  );
};
