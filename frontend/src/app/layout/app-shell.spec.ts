import { Component } from '@angular/core';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { en_US, provideNzI18n } from 'ng-zorro-antd/i18n';
import { AuthService } from '../core/auth.service';
import { AppShell } from './app-shell';

@Component({ template: '<p>child page</p>' })
class ChildPage {}

const providers = [provideNzI18n(en_US), provideHttpClient(), provideHttpClientTesting()];

describe('AppShell', () => {
  it('renders the original patient navigation in order and an accessible mobile menu button', async () => {
    await TestBed.configureTestingModule({ imports: [AppShell], providers: [provideRouter([]), ...providers] }).compileComponents();
    TestBed.inject(AuthService).user.set({ id: '1', email: 'p@example.test', firstName: 'Kamala', lastName: 'Perera', role: 'Patient' });
    const fixture = TestBed.createComponent(AppShell);
    fixture.detectChanges();
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    const labels = Array.from(el.querySelectorAll('aside .nav a')).map((a) => a.textContent?.trim());
    expect(labels).toEqual(['Dashboard', 'Find Doctors', 'My Appointments', 'Notifications', 'My Profile']);
    expect(el.querySelector('button[aria-label="Open navigation menu"]')).not.toBeNull();
    expect(el.textContent).toContain('Kamala Perera'); // the signed-in user, not the prototype's hard-coded "Nimal Raj"
    expect(el.textContent).not.toContain('Nimal Raj');
  });

  it('shows the staff menu for a receptionist', async () => {
    await TestBed.configureTestingModule({ imports: [AppShell], providers: [provideRouter([]), ...providers] }).compileComponents();
    TestBed.inject(AuthService).user.set({ id: '2', email: 'r@example.test', firstName: 'Dilani', lastName: 'J', role: 'Receptionist' });
    const fixture = TestBed.createComponent(AppShell);
    fixture.detectChanges();
    const labels = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('aside .nav a')).map((a) => a.textContent?.trim());
    expect(labels).toContain('Patients');
    expect(labels).toContain('Message Log');
    expect(labels).not.toContain('Find Doctors');
  });

  // Regression: the shell crashed when it was created as a routed parent during the first navigation
  // (it read ActivatedRoute.snapshot before the router had set it). Found during browser verification.
  it('works as a routed parent and shows the child route heading', async () => {
    TestBed.configureTestingModule({
      providers: [...providers, provideRouter([
        { path: '', component: AppShell, children: [{ path: 'status', component: ChildPage, data: { heading: 'System Status' } }] },
      ])],
    });
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/status');
    harness.detectChanges();
    const el = harness.routeNativeElement as HTMLElement;
    expect(el.querySelector('.heading')?.textContent?.trim()).toBe('System Status');
    expect(el.textContent).toContain('child page');
  });
});
