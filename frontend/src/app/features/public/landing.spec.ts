import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { en_US, provideNzI18n } from 'ng-zorro-antd/i18n';
import { routes } from '../../app.routes';
import { signedInGuard } from '../../core/guards';
import { AuthService } from '../../core/auth.service';
import { AuthLayout } from '../../shared/ui/auth-layout';
import { Landing, ONLINE_CONSULTATION_AVAILABLE } from './landing';

const providers = [provideNzI18n(en_US), provideHttpClient(), provideHttpClientTesting()];

async function render(signedInAs?: 'Patient' | 'Doctor'): Promise<HTMLElement> {
  await TestBed.configureTestingModule({ imports: [Landing], providers: [provideRouter([]), ...providers] }).compileComponents();
  if (signedInAs) TestBed.inject(AuthService).user.set({ id: '1', email: 'p@example.test', firstName: 'Amaya', lastName: 'S', role: signedInAs });
  const fixture = TestBed.createComponent(Landing);
  fixture.detectChanges();
  await fixture.whenStable();
  return fixture.nativeElement as HTMLElement;
}

const hrefs = (el: HTMLElement) => Array.from(el.querySelectorAll('a')).map((a) => a.getAttribute('href'));

describe('Landing page', () => {
  it('shows every required section to an anonymous visitor', async () => {
    const el = await render();
    expect(el.querySelector('header nav')).not.toBeNull();
    expect(el.querySelector('h1')?.textContent).toContain('Smart Clinic');
    for (const id of ['services', 'booking', 'online', 'about']) expect(el.querySelector(`section#${id}`)).not.toBeNull();
    expect(el.querySelector('footer')).not.toBeNull();
    expect(el.querySelectorAll('#services article').length).toBe(4);
    expect(hrefs(el)).toContain('/login');
    expect(hrefs(el)).toContain('/register');
    expect(el.textContent).not.toContain('Go to Dashboard');
  });

  /** Renders the online section; `serverOnline` answers GET /api/clinic/features (undefined = not answered yet). */
  async function renderOnline(signedInAs?: 'Patient' | 'Doctor', serverOnline?: boolean | 'error'): Promise<HTMLElement> {
    await TestBed.configureTestingModule({ imports: [Landing], providers: [provideRouter([]), ...providers] }).compileComponents();
    if (signedInAs) TestBed.inject(AuthService).user.set({ id: '1', email: 'p@example.test', firstName: 'Amaya', lastName: 'S', role: signedInAs });
    const fixture = TestBed.createComponent(Landing);
    fixture.detectChanges();
    const req = TestBed.inject(HttpTestingController).expectOne('/api/clinic/features');
    expect(req.request.method).toBe('GET');
    if (serverOnline === 'error') req.flush(null, { status: 503, statusText: 'Unavailable' });
    else if (serverOnline !== undefined) req.flush({ onlineConsultation: serverOnline, onlineJoinOpensMinutesBefore: 15, onlineJoinClosesMinutesAfterEnd: 30 });
    await fixture.whenStable(); await new Promise((r) => setTimeout(r)); fixture.detectChanges();
    return fixture.nativeElement.querySelector('section#online') as HTMLElement;
  }

  it('advertises online consultation publicly, with no "Coming soon" and no preview label', async () => {
    expect(ONLINE_CONSULTATION_AVAILABLE).toBe(true);
    const online = await renderOnline(undefined, true);
    expect(online.textContent).not.toContain('Coming soon');
    expect(online.textContent).not.toContain('preview');
    expect(online.textContent).toContain('Zoom');
    // Anonymous visitors sign in first and then land in the online booking flow.
    expect(online.querySelector('[data-test=book-online]')?.getAttribute('href')).toBe('/login?returnUrl=%2Fpatient%2Fdoctors%3Ftype%3Donline');
  });

  it('sends signed-in patients from "Book Online Consultation" to doctor search with online preselected', async () => {
    const online = await renderOnline('Patient', true);
    const link = online.querySelector('[data-test=book-online]');
    expect(link?.textContent).toContain('Book Online Consultation');
    expect(link?.getAttribute('href')).toBe('/patient/doctors?type=online');
  });

  it('follows the server switch: when online booking is off, offers an in-person visit instead', async () => {
    const online = await renderOnline(undefined, false);
    expect(online.querySelector('[data-test=book-online]')).toBeNull();
    expect(online.querySelector('[data-test=online-off]')?.textContent).toContain('not available at the moment');
    expect(online.textContent).toContain('Book an In-Person Visit');
  });

  it('keeps the button when the switch cannot be read (the booking API still enforces it)', async () => {
    expect((await renderOnline(undefined, 'error')).querySelector('[data-test=book-online]')).not.toBeNull();
  });

  it('offers signed-in users their dashboard instead of Sign In / Register', async () => {
    const el = await render('Patient');
    expect(el.textContent).toContain('Go to Dashboard');
    expect(hrefs(el)).toContain('/patient/dashboard');
    expect(hrefs(el)).toContain('/patient/doctors'); // "Book an Appointment" goes straight to doctor search
    expect(hrefs(el)).not.toContain('/register');
  });

  it('sends signed-in staff to their own dashboard from the booking button', async () => {
    const el = await render('Doctor');
    expect(hrefs(el)).toContain('/doctor/dashboard');
    expect(hrefs(el)).not.toContain('/patient/doctors');
  });

  it('opens and closes an accessible mobile menu', async () => {
    await TestBed.configureTestingModule({ imports: [Landing], providers: [provideRouter([]), ...providers] }).compileComponents();
    const fixture = TestBed.createComponent(Landing);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const button = el.querySelector('button[aria-controls="landing-menu"]') as HTMLButtonElement;
    expect(button.getAttribute('aria-expanded')).toBe('false');
    expect(el.querySelector('#landing-menu')).toBeNull();
    button.click();
    fixture.detectChanges();
    expect(button.getAttribute('aria-expanded')).toBe('true');
    expect(el.querySelector('#landing-menu')).not.toBeNull();
  });
});

// These two tests navigate the REAL route table, so each one lazy-imports page chunks on first use. Alone they take
// under 2 s, but in the full parallel run on a busy PC one took 5.4 s and hit Vitest's 5 s default (Phase 7).
// The explicit timeout only allows for that loading time; no assertion is changed.
const ROUTING_TIMEOUT_MS = 15_000;

describe('Public routing', () => {
  it('shows the landing page at "/" without any guard, and sends unknown URLs there', { timeout: ROUTING_TIMEOUT_MS }, async () => {
    const root = routes.find((r) => r.path === '' && r.pathMatch === 'full');
    expect(root?.canActivate).toBeUndefined();
    expect(root?.redirectTo).toBeUndefined();
    expect(routes.find((r) => r.path === '**')?.redirectTo).toBe('');

    TestBed.configureTestingModule({ providers: [provideRouter(routes), ...providers] });
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/');
    expect(harness.routeNativeElement?.querySelector('m-landing-header')).not.toBeNull();
    await harness.navigateByUrl('/this-page-does-not-exist');
    expect(TestBed.inject(Router).url).toBe('/');
  });

  it('keeps the protected application behind the sign-in guard', { timeout: ROUTING_TIMEOUT_MS }, async () => {
    const shell = routes.find((r) => r.path === '' && r.children);
    expect(shell?.canActivate).toContain(signedInGuard);

    TestBed.configureTestingModule({ providers: [provideRouter(routes), ...providers] });
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/patient/dashboard');
    expect(TestBed.inject(Router).url).toBe('/login?returnUrl=%2Fpatient%2Fdashboard');
  });
});

@Component({ imports: [AuthLayout], template: '<m-auth-layout><p>form</p></m-auth-layout>' })
class AuthHost {}

describe('Auth layout', () => {
  it('has a Back to Home link to the landing page', async () => {
    await TestBed.configureTestingModule({ imports: [AuthHost], providers: [provideRouter([])] }).compileComponents();
    const fixture = TestBed.createComponent(AuthHost);
    fixture.detectChanges();
    const back = (fixture.nativeElement as HTMLElement).querySelector('a.back');
    expect(back?.textContent).toContain('Back to Home');
    expect(back?.getAttribute('href')).toBe('/');
  });
});
