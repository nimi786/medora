import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { AuthService } from './auth.service';
import { guestGuard, roleGuard } from './guards';
import { Role } from './models';

describe('route guards', () => {
  const run = (guard: ReturnType<typeof roleGuard>, url = '/x') =>
    TestBed.runInInjectionContext(() => guard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot));

  function signIn(role: Role | null) {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    TestBed.inject(AuthService).user.set(role ? { id: '1', email: 'a@example.test', firstName: 'A', lastName: 'B', role } : null);
  }

  it('sends anonymous users to login with a return URL', () => {
    signIn(null);
    const r = run(roleGuard('Patient'), '/patient/appointments') as UrlTree;
    expect(r.toString()).toBe('/login?returnUrl=%2Fpatient%2Fappointments');
  });

  it('redirects a user with the wrong role to their own dashboard', () => {
    signIn('Patient');
    expect((run(roleGuard('Receptionist')) as UrlTree).toString()).toBe('/patient/dashboard');
  });

  it('allows the right role', () => {
    signIn('Doctor');
    expect(run(roleGuard('Doctor', 'Receptionist'))).toBe(true);
  });

  it('keeps signed-in users away from the login page', () => {
    signIn('Receptionist');
    expect((run(guestGuard) as UrlTree).toString()).toBe('/reception/dashboard');
  });
});
