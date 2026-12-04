import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';
import { Role } from './models';

/**
 * Route guards improve the user experience only. Every API endpoint enforces the same rules on the server,
 * so bypassing a guard in the browser does not grant access to any data.
 */
export const roleGuard = (...roles: Role[]): CanActivateFn => (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);
  const role = auth.role();
  if (!role) return router.createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
  return roles.includes(role) ? true : router.createUrlTree([auth.homeFor(role)]);
};

export const signedInGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  return auth.isSignedIn() ? true : inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });
};

/** Login/register pages: signed-in users go straight to their dashboard. */
export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.isSignedIn() ? inject(Router).createUrlTree([auth.homeFor(auth.role())]) : true;
};
