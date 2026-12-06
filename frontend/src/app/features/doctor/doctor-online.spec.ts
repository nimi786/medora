import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { en_US, provideNzI18n } from 'ng-zorro-antd/i18n';
import { AuthService } from '../../core/auth.service';
import { TEST_MEETING_URL, appointment, onlineNow } from '../../testing/fixtures';
import { Consultation, DoctorDashboard } from './doctor-pages';

// Phase 5: the doctor sees online appointments, manages the Zoom link and can join; notes and completion are unchanged.
const providers = [provideRouter([]), provideNzI18n(en_US), provideHttpClient(), provideHttpClientTesting()];
const tick = () => new Promise((resolve) => setTimeout(resolve));

async function configure<T>(component: new (...args: never[]) => T) {
  await TestBed.configureTestingModule({ imports: [component], providers }).compileComponents();
  TestBed.inject(AuthService).user.set({ id: 'd1', email: 'doctor@example.test', firstName: 'Test', lastName: 'Doctor', role: 'Doctor' });
  return TestBed.inject(HttpTestingController);
}

describe('Doctor portal — online consultations', () => {
  it('marks online appointments and their link status on the dashboard', async () => {
    const http = await configure(DoctorDashboard);
    const f = TestBed.createComponent(DoctorDashboard);
    f.detectChanges();
    http.expectOne('/api/dashboard/doctor').flush({
      doctorId: 3, firstName: 'Test', lastName: 'Doctor', specialization: 'General Medicine', todayTotal: 2, waiting: 0, completed: 0, upcomingWeek: 2,
      onlineToday: 1, onlineWithoutLink: 0,
      today: [appointment({ id: 1 }), onlineNow({ id: 2, hasMeetingLink: true })],
    });
    await tick(); f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-test=online-today]')?.textContent).toContain('1 online');
    const rows = Array.from(el.querySelectorAll('tbody tr')).map((r) => r.textContent ?? '');
    expect(rows[0]).toContain('In-person');
    expect(rows[1]).toContain('Online');
    expect(rows[1]).toContain('Link added');
  });

  it('shows link management and Join on an online consultation, keeping notes and completion', async () => {
    const http = await configure(Consultation);
    const f = TestBed.createComponent(Consultation);
    f.componentRef.setInput('id', '5');
    f.detectChanges();
    http.expectOne('/api/appointments/5').flush(onlineNow({ hasMeetingLink: false }));
    await tick();
    http.expectOne('/api/patients/8/history').flush([]);
    await tick(); f.detectChanges();
    http.expectOne('/api/appointments/5/meeting-link').flush({ appointmentId: 5, hasLink: false, host: null, updatedAt: null, url: null });
    await tick(); f.detectChanges();
    const el = f.nativeElement as HTMLElement;

    expect(el.querySelector('m-meeting-link')).not.toBeNull();
    expect(el.querySelector('m-join-online')?.textContent).toContain('Join Online Consultation');
    expect(el.textContent).toContain('No check-in is needed');
    expect(el.textContent).toContain('Save notes');            // consultation notes unchanged
    expect(el.textContent).toContain('Complete appointment');  // completion unchanged

    // Saving a link updates the Join panel's link status (the URL stays in the link form only).
    const input = el.querySelector('m-meeting-link input') as HTMLInputElement;
    input.value = TEST_MEETING_URL; input.dispatchEvent(new Event('input')); f.detectChanges();
    Array.from(el.querySelectorAll('m-meeting-link button')).find((b) => b.textContent?.includes('Save link'))!.dispatchEvent(new Event('click'));
    http.expectOne('/api/appointments/5/meeting-link').flush({ appointmentId: 5, hasLink: true, host: 'zoom.us', updatedAt: new Date().toISOString(), url: TEST_MEETING_URL });
    await tick(); f.detectChanges();
    expect(el.querySelector('m-join-online')?.textContent).toContain('Meeting link ready');
    http.verify();
  });

  it('shows no online panel for in-person consultations', async () => {
    const http = await configure(Consultation);
    const f = TestBed.createComponent(Consultation);
    f.componentRef.setInput('id', '5');
    f.detectChanges();
    http.expectOne('/api/appointments/5').flush(appointment());
    await tick();
    http.expectOne('/api/patients/8/history').flush([]);
    await tick(); f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('m-meeting-link')).toBeNull();
    expect(el.querySelector('m-join-online')).toBeNull();
    expect(el.textContent).toContain('In-person');
    http.verify();
  });
});
