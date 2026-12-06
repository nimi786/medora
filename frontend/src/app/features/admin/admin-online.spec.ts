import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { en_US, provideNzI18n } from 'ng-zorro-antd/i18n';
import { AuthService } from '../../core/auth.service';
import { todayIso } from '../../core/format';
import { Reports } from '../shared/reports';
import { appointment } from '../../testing/fixtures';
import { AdminDashboard } from './admin-pages';

// Phase 5: Admin sees online consultations, manages link availability, never sees the link and never joins.
const providers = [provideRouter([]), provideNzI18n(en_US), provideHttpClient(), provideHttpClientTesting()];
const tick = () => new Promise((resolve) => setTimeout(resolve));
const at = (hhmm: string) => `${todayIso()}T${hhmm}:00+05:30`;

async function renderDashboard() {
  await TestBed.configureTestingModule({ imports: [AdminDashboard], providers }).compileComponents();
  TestBed.inject(AuthService).user.set({ id: 'a1', email: 'admin@example.test', firstName: 'Test', lastName: 'Admin', role: 'Admin' });
  const http = TestBed.inject(HttpTestingController);
  const f = TestBed.createComponent(AdminDashboard);
  f.detectChanges();
  http.expectOne('/api/dashboard/admin').flush({
    total: 2, awaitingArrival: 1, checkedIn: 0, completed: 0, cancelled: 0, unpaid: 2, revenueToday: 0, activeDoctors: 1, patients: 2,
    onlineToday: 1, onlineWithoutLink: 1,
    today: [
      appointment({ id: 1, reference: 'MED-IN', startAt: at('09:00'), consultationType: 'InPerson' }),
      appointment({ id: 2, reference: 'MED-ON', startAt: at('10:00'), consultationType: 'Online', hasMeetingLink: false }),
    ],
  });
  await tick(); f.detectChanges();
  return { f, el: f.nativeElement as HTMLElement, http };
}

const row = (el: HTMLElement, ref: string) => Array.from(el.querySelectorAll('tbody tr')).find((r) => r.textContent?.includes(ref)) as HTMLElement;
const buttons = (r: HTMLElement) => Array.from(r.querySelectorAll('button')).map((b) => b.textContent?.trim());

describe('Admin dashboard — online consultations', () => {
  it('shows type, link availability and online counts; no check-in and no join for online', async () => {
    const { el } = await renderDashboard();
    expect(el.querySelector('[data-test=online-today]')?.textContent).toContain('1 online');
    expect(el.querySelector('[data-test=online-today]')?.textContent).toContain('1 without a meeting link');

    const inPerson = row(el, 'MED-IN');
    expect(inPerson.textContent).toContain('In-person');
    expect(buttons(inPerson)).toContain('Check in');

    const online = row(el, 'MED-ON');
    expect(online.textContent).toContain('Online');
    expect(online.textContent).toContain('No link yet');
    expect(buttons(online)).not.toContain('Check in');
    expect(buttons(online)).toContain('Add link');
    expect(online.textContent).not.toContain('Join');
    expect(buttons(online)).toContain('Record payment'); // payments unchanged
  });

  it('opens the link dialog without ever receiving the URL', async () => {
    const { f, el, http } = await renderDashboard();
    Array.from(row(el, 'MED-ON').querySelectorAll('button')).find((b) => b.textContent?.includes('Add link'))!.click();
    f.detectChanges(); await f.whenStable(); f.detectChanges();
    const get = http.expectOne('/api/appointments/2/meeting-link');
    expect(get.request.method).toBe('GET');
    get.flush({ appointmentId: 2, hasLink: false, host: null, updatedAt: null, url: null });
    await tick(); f.detectChanges();
    expect(document.body.textContent).toContain('never shown to Admin');
    expect(document.body.innerHTML).not.toContain('1234567890');
    expect(document.body.textContent).not.toContain('Join');
  });
});

describe('Reports — consultation type', () => {
  it('shows online and in-person counts from the server', async () => {
    await TestBed.configureTestingModule({ imports: [Reports], providers }).compileComponents();
    TestBed.inject(AuthService).user.set({ id: 'a1', email: 'admin@example.test', firstName: 'Test', lastName: 'Admin', role: 'Admin' });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(Reports);
    f.detectChanges();
    http.expectOne((r) => r.url === '/api/reports/summary').flush({
      total: 5, byStatus: [{ status: 'Completed', count: 3 }], byDoctor: [], patientActivity: [], payments: null, byChannel: [], schedules: [],
      byConsultationType: [{ type: 'InPerson', count: 3, completed: 2 }, { type: 'Online', count: 2, completed: 1 }],
    });
    await tick(); f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Online Consultations');
    const rows = Array.from(el.querySelectorAll('[data-test=by-type] .bar-row')).map((r) => r.textContent?.replace(/\s+/g, '') ?? '');
    expect(rows).toEqual(['In-person3', 'Online2']);
    const completed = Array.from(el.querySelectorAll('[data-test=by-type] .sub')).map((r) => r.textContent?.trim());
    expect(completed).toEqual(['2 completed', '1 completed']);
  });
});
