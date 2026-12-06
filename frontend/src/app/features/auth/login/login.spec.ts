import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideHttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { en_US, provideNzI18n } from 'ng-zorro-antd/i18n';
import { vi } from 'vitest';
import { Login } from './login';

describe('Login', () => {
  async function setup() {
    await TestBed.configureTestingModule({
      imports: [Login],
      providers: [provideRouter([]), provideNzI18n(en_US), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(Login);
    await fixture.whenStable();
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  function type(el: HTMLElement, selector: string, value: string) {
    const input = el.querySelector<HTMLInputElement>(selector)!;
    input.value = value; input.dispatchEvent(new Event('input'));
  }

  it('renders the original design content', async () => {
    const { el } = await setup();
    for (const text of ['Welcome Back', 'Sign in to continue to Medora', 'Be Healthy, Be Happy', 'Remember me', 'Forgot Password?', 'Create an Account'])
      expect(el.textContent).toContain(text);
  });

  it('does not prefill the password (prototype bug fixed)', async () => {
    const { el } = await setup();
    expect(el.querySelector<HTMLInputElement>('input[type=password]')!.value).toBe('');
  });

  it('shows validation errors and sends nothing when the form is empty', async () => {
    const { fixture, el } = await setup();
    el.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    fixture.detectChanges(); await fixture.whenStable(); fixture.detectChanges();
    expect(el.textContent).toContain('Email address is required.');
    expect(el.textContent).toContain('Password is required.');
    TestBed.inject(HttpTestingController).verify(); // no HTTP calls
  });

  it('signs in through the API and goes to the role dashboard', async () => {
    const { fixture, el } = await setup();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    type(el, '#email', 'patient@example.test');
    type(el, '#password', 'Example123');
    el.querySelector<HTMLButtonElement>('button[type=submit]')!.click();

    const req = TestBed.inject(HttpTestingController).expectOne('/api/auth/login');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ email: 'patient@example.test', password: 'Example123', rememberMe: false });
    req.flush({ id: '1', email: 'patient@example.test', firstName: 'P', lastName: 'T', role: 'Patient' });
    await fixture.whenStable();
    expect(navigate).toHaveBeenCalledWith('/patient/dashboard');
  });

  it('returns to the online booking flow requested from the landing page after sign-in', async () => {
    await TestBed.configureTestingModule({
      providers: [provideRouter([{ path: 'login', component: Login }]), provideNzI18n(en_US), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    const harness = await RouterTestingHarness.create('/login?returnUrl=%2Fpatient%2Fdoctors%3Ftype%3Donline');
    const el = harness.routeNativeElement!;
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    type(el, '#email', 'patient@example.test');
    type(el, '#password', 'Example123');
    el.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/login')
      .flush({ id: '1', email: 'patient@example.test', firstName: 'P', lastName: 'T', role: 'Patient' });
    await harness.fixture.whenStable();
    expect(navigate).toHaveBeenCalledWith('/patient/doctors?type=online');
  });

  it('shows the server message and the resend link when the email is not verified', async () => {
    const { fixture, el } = await setup();
    type(el, '#email', 'new@example.test');
    type(el, '#password', 'Example123');
    el.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    TestBed.inject(HttpTestingController).expectOne('/api/auth/login').flush(
      { title: 'Please verify your email address before signing in.', code: 'email_not_confirmed' }, { status: 403, statusText: 'Forbidden' });
    await fixture.whenStable(); fixture.detectChanges();
    expect(el.textContent).toContain('Please verify your email address before signing in.');
    expect(el.textContent).toContain('Resend verification email');
    expect(el.querySelector<HTMLInputElement>('#password')!.value).toBe(''); // password cleared after a failure
  });
});
