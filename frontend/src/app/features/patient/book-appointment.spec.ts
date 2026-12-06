import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { en_US, provideNzI18n } from 'ng-zorro-antd/i18n';
import { AuthService } from '../../core/auth.service';
import { appointment, iso } from '../../testing/fixtures';
import { BookAppointment } from './book-appointment';

// Phase 5: consultation type in booking (in-person by default, online on request, never a silent fallback).
const DOCTOR = { id: 3, name: 'Dr. Test Doctor', initials: 'TD', title: 'General Physician', consultationFee: 2500, nextAvailable: null };
const SLOT = { startAt: '2026-12-08T10:00:00+05:30', endAt: '2026-12-08T10:30:00+05:30', available: true };
const tick = () => new Promise((resolve) => setTimeout(resolve));

async function setup(role: 'Patient' | 'Admin' = 'Patient', inputs: Record<string, string> = {}, serverOnline = true) {
  await TestBed.configureTestingModule({
    imports: [BookAppointment],
    providers: [provideRouter([]), provideNzI18n(en_US), provideHttpClient(), provideHttpClientTesting()],
  }).compileComponents();
  TestBed.inject(AuthService).user.set({ id: 'u1', email: 'user@example.test', firstName: 'Test', lastName: 'User', role });
  const http = TestBed.inject(HttpTestingController);
  const f = TestBed.createComponent(BookAppointment);
  f.componentRef.setInput('doctorId', '3');
  for (const [k, v] of Object.entries(inputs)) f.componentRef.setInput(k, v);
  f.detectChanges();
  http.expectOne('/api/clinic/features').flush({ onlineConsultation: serverOnline, onlineJoinOpensMinutesBefore: 15, onlineJoinClosesMinutesAfterEnd: 30 });
  http.expectOne('/api/doctors/3').flush(DOCTOR);
  await tick();
  if (role === 'Admin') { http.expectOne((r) => r.url === '/api/patients').flush([{ id: 8, firstName: 'Test', lastName: 'Patient', email: 'patient@example.test' }]); await tick(); }
  http.expectOne((r) => r.url === '/api/doctors/3/slots').flush([SLOT]);
  await tick(); f.detectChanges();
  const el = f.nativeElement as HTMLElement;
  return { f, el, http };
}

const typeButton = (el: HTMLElement, type: string) => el.querySelector(`button[data-type=${type}]`) as HTMLButtonElement;
async function pickSlotAndConfirm(f: { detectChanges(): void }, el: HTMLElement) {
  (el.querySelector('button.slot') as HTMLButtonElement).click(); f.detectChanges();
  Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes('Confirm Appointment'))!.click();
}

describe('BookAppointment — consultation type', () => {
  it('defaults to an in-person visit and sends it in the booking request', async () => {
    const { f, el, http } = await setup();
    expect(typeButton(el, 'InPerson').getAttribute('aria-pressed')).toBe('true');
    expect(typeButton(el, 'Online').getAttribute('aria-pressed')).toBe('false');
    expect(el.querySelector('aside')?.textContent).toContain('In-person');

    await pickSlotAndConfirm(f, el);
    const req = http.expectOne('/api/appointments');
    expect(req.request.body).toEqual({ doctorId: 3, startAt: SLOT.startAt, reason: null, patientId: null, consultationType: 'InPerson' });
    req.flush(appointment({ startAt: SLOT.startAt }));
    await tick(); f.detectChanges();
    expect(el.textContent).toContain('Appointment confirmed');
    expect(el.textContent).toContain('Pay now (simulated)'); // payment flow unchanged
    expect(el.querySelector('[data-test=online-confirmation]')).toBeNull();
    http.verify();
  });

  it('books an online consultation and shows the type and join information in the confirmation', async () => {
    const { f, el, http } = await setup();
    typeButton(el, 'Online').click(); f.detectChanges();
    expect(typeButton(el, 'Online').getAttribute('aria-pressed')).toBe('true');
    expect(el.querySelector('aside')?.textContent).toContain('Online');
    expect(el.textContent).toContain('their own Zoom account');

    await pickSlotAndConfirm(f, el);
    const req = http.expectOne('/api/appointments');
    expect(req.request.body.consultationType).toBe('Online');
    req.flush(appointment({ startAt: SLOT.startAt, consultationType: 'Online', joinOpensAt: '2026-12-08T09:45:00+05:30', joinClosesAt: '2026-12-08T11:00:00+05:30' }));
    await tick(); f.detectChanges();
    const note = el.querySelector('[data-test=online-confirmation]')?.textContent ?? '';
    expect(note).toContain('the doctor will add the Zoom meeting link');
    expect(note).toContain('09:45 AM');
    expect(el.querySelector('.done')?.textContent).toContain('Online');
    expect(el.textContent).toContain('Pay now (simulated)');
  });

  it('explains when online booking is switched off and never silently books in person', async () => {
    const { f, el, http } = await setup();
    typeButton(el, 'Online').click(); f.detectChanges();
    await pickSlotAndConfirm(f, el);
    http.expectOne('/api/appointments').flush(
      { title: 'Online consultations are not available at the moment. Please book an in-person visit.', code: 'online_unavailable' },
      { status: 409, statusText: 'Conflict' });
    await tick(); f.detectChanges();
    expect(el.querySelector('[data-test=online-unavailable]')?.textContent?.replace(/\s+/g, ' ')).toContain('no appointment was booked');
    expect(typeButton(el, 'Online').getAttribute('aria-pressed')).toBe('true'); // choice kept, not switched to in-person
    expect(el.textContent).not.toContain('Appointment confirmed');
    http.verify(); // no second (in-person) booking request was sent
  });

  it('follows the server switch: online off is explained up front and Confirm is disabled; in-person still books', async () => {
    const { f, el, http } = await setup('Patient', { type: 'online' }, false);
    expect(typeButton(el, 'Online').getAttribute('aria-pressed')).toBe('true'); // the patient's choice is kept
    expect(el.querySelector('[data-test=online-off]')?.textContent).toContain('not available at the moment');
    (el.querySelector('button.slot') as HTMLButtonElement).click(); f.detectChanges();
    const confirmBtn = () => Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes('Confirm Appointment'))!;
    expect(confirmBtn().disabled).toBe(true);
    http.verify(); // nothing was sent

    typeButton(el, 'InPerson').click(); f.detectChanges();
    expect(confirmBtn().disabled).toBe(false);
    confirmBtn().click();
    expect(http.expectOne('/api/appointments').request.body.consultationType).toBe('InPerson');
  });

  it('preselects online when opened with ?type=online', async () => {
    const { el } = await setup('Patient', { type: 'online' });
    expect(typeButton(el, 'Online').getAttribute('aria-pressed')).toBe('true');
  });

  it('lets the Admin choose the consultation type when booking for a patient', async () => {
    const { f, el, http } = await setup('Admin', { patientId: '8' });
    typeButton(el, 'Online').click(); f.detectChanges();
    await pickSlotAndConfirm(f, el);
    const req = http.expectOne('/api/appointments');
    expect(req.request.body).toEqual(expect.objectContaining({ patientId: 8, consultationType: 'Online' }));
    req.flush(appointment({ consultationType: 'Online', joinOpensAt: iso(60), joinClosesAt: iso(120) }));
    await tick(); f.detectChanges();
    expect(el.querySelector('[data-test=online-confirmation]')?.textContent).toContain('add the link the doctor gives you');
    expect(el.textContent).not.toContain('Pay now (simulated)'); // Admin records cash payments elsewhere
  });

  it('keeps the original type when rescheduling and tells the Admin to review the Zoom meeting', async () => {
    await TestBed.configureTestingModule({
      imports: [BookAppointment],
      providers: [provideRouter([]), provideNzI18n(en_US), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    TestBed.inject(AuthService).user.set({ id: 'u1', email: 'admin@example.test', firstName: 'Test', lastName: 'Admin', role: 'Admin' });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(BookAppointment);
    f.componentRef.setInput('doctorId', '3'); f.componentRef.setInput('reschedule', '5');
    f.detectChanges();
    http.expectOne('/api/doctors/3').flush(DOCTOR); await tick();
    http.expectOne('/api/appointments/5').flush(appointment({ consultationType: 'Online', hasMeetingLink: true, startAt: SLOT.startAt })); await tick();
    http.expectOne((r) => r.url === '/api/patients').flush([]); await tick();
    http.expectOne((r) => r.url === '/api/doctors/3/slots').flush([SLOT]); await tick(); f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    expect(typeButton(el, 'Online')).toBeNull(); // the type cannot be changed by rescheduling
    expect(el.querySelector('aside')?.textContent).toContain('Online');

    (el.querySelector('button.slot') as HTMLButtonElement).click(); f.detectChanges();
    Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes('Confirm New Time'))!.click();
    const req = http.expectOne('/api/appointments/5/reschedule');
    expect(req.request.body).toEqual({ startAt: SLOT.startAt });
    req.flush(appointment({ consultationType: 'Online', hasMeetingLink: true }));
    await tick(); f.detectChanges();
    expect(el.querySelector('[data-test=online-confirmation]')?.textContent).toContain('change the meeting time in Zoom');
  });
});
