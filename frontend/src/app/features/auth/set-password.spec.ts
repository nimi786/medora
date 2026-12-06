import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { en_US, provideNzI18n } from 'ng-zorro-antd/i18n';
import { SetPassword } from './auth-pages';

// Phase 3: the doctor sets the password exactly once, on the invitation (activation) page.
describe('SetPassword', () => {
  async function open(url: string) {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'accept-invitation', component: SetPassword, data: { mode: 'invitation' } },
          { path: 'reset-password', component: SetPassword, data: { mode: 'reset' } },
        ]),
        provideNzI18n(en_US), provideHttpClient(), provideHttpClientTesting(),
      ],
    });
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url, SetPassword);
    harness.detectChanges();
    return { harness, el: harness.routeNativeElement as HTMLElement };
  }

  function type(el: HTMLElement, selector: string, value: string) {
    const input = el.querySelector<HTMLInputElement>(selector)!;
    input.value = value; input.dispatchEvent(new Event('input'));
  }

  it('shows an activation page with one password and its confirmation', async () => {
    const { el } = await open('/accept-invitation?userId=u-1&token=tok-1');
    expect(el.querySelector('h2')?.textContent).toContain('Activate your doctor account');
    expect(el.querySelectorAll('input[type=password]').length).toBe(2); // password + confirm, entered once
    expect(el.textContent).toContain('Confirm Password');
    expect(el.textContent).not.toContain('New Password');
    expect(el.querySelector('button[type=submit]')?.textContent).toContain('Activate account');
  });

  it('activates the account with a single accept-invitation request', async () => {
    const { harness, el } = await open('/accept-invitation?userId=u-1&token=tok-1');
    type(el, '#pw', 'Doctor-Pass-123'); type(el, '#pw2', 'Doctor-Pass-123');
    el.querySelector<HTMLButtonElement>('button[type=submit]')!.click();

    const http = TestBed.inject(HttpTestingController);
    const req = http.expectOne('/api/auth/accept-invitation');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ userId: 'u-1', token: 'tok-1', password: 'Doctor-Pass-123' });
    req.flush({ message: 'Your account is active and your password has been set. You can now sign in.' });
    await harness.fixture.whenStable(); harness.detectChanges();

    expect(el.textContent).toContain('Your account is active');
    expect(el.querySelector('input[type=password]')).toBeNull(); // the form is gone: the password is set once
    http.expectNone('/api/auth/reset-password');
    http.verify();
  });

  it('sends nothing when the passwords do not match', async () => {
    const { harness, el } = await open('/accept-invitation?userId=u-1&token=tok-1');
    type(el, '#pw', 'Doctor-Pass-123'); type(el, '#pw2', 'Doctor-Pass-124');
    el.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    await harness.fixture.whenStable(); harness.detectChanges();
    TestBed.inject(HttpTestingController).verify();
  });

  it('keeps the normal password-reset page unchanged', async () => {
    const { el } = await open('/reset-password?email=p%40example.test&token=tok-2');
    expect(el.querySelector('h2')?.textContent).toContain('Reset Password');
    expect(el.textContent).toContain('New Password');
    type(el, '#pw', 'Patient-Pass-123'); type(el, '#pw2', 'Patient-Pass-123');
    el.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    const req = TestBed.inject(HttpTestingController).expectOne('/api/auth/reset-password');
    expect(req.request.body).toEqual({ email: 'p@example.test', token: 'tok-2', newPassword: 'Patient-Pass-123' });
  });
});
