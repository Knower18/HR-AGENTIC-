import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from '../auth.service';

/** Only Admin / HrManager may enter (mirrors the backend HrOnly policy). Others go to the dashboard. */
export const hrGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);
  if (!auth.isAuthenticated()) {
    return router.createUrlTree(['/login']);
  }
  return auth.isHr() ? true : router.createUrlTree(['/dashboard']);
};
