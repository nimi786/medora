import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { en_US, provideNzI18n } from 'ng-zorro-antd/i18n';
import { AuthService } from '../../core/auth.service';
import { Appointment, JoinInfo } from '../../core/models';
import { TEST_MEETING_URL, appointment, iso, onlineNow } from '../../testing/fixtures';
import { ConsultationTypeTag, JoinOnline, MeetingLinkManager, joinErrorMessage, joinState } from './consultation';

const providers = [provideRouter([]), provideNzI18n(en_US), provideHttpClient(), provideHttpClientTesting()];

function signIn(role: 'Patient' | 'Doctor' | 'Admin'): void {
  TestBed.inject(AuthService).user.set({ id: 'u1', email: 'user@example.test', firstName: 'Test', lastName: 'User', role });
}

const conflict = (body: object) => new HttpErrorResponse({ status: 409, error: body });
const tick = () => new Promise((resolve) => setTimeout(resolve));

describe('joinState (display only; the server decides)', () => {
  it('describes every online state and ignores in-person appointments', () => {
    expect(joinState(appointment())).toBe('in-person');
    expect(joinState(onlineNow())).toBe('ready');
    expect(joinState(onlineNow({ joinOpensAt: iso(60), joinClosesAt: iso(120) }))).toBe('waiting');
    expect(joinState(onlineNow({ joinOpensAt: iso(-120), joinClosesAt: iso(-5) }))).toBe('expired');
    expect(joinState(onlineNow({ status: 'Cancelled' }))).toBe('cancelled');
    expect(joinState(onlineNow({ status: 'Completed' }))).toBe('completed');
    expect(joinState(onlineNow({ status: 'NoShow' }))).toBe('no-show');
  });
});

describe('joinErrorMessage', () => {
  it('explains each server join code', () => {
    expect(joinErrorMessage(conflict({ code: 'join_not_open', opensAt: '2026-12-08T09:45:00+05:30' }), false)).toContain('too early');
    expect(joinErrorMessage(conflict({ code: 'join_not_open', opensAt: '2026-12-08T09:45:00+05:30' }), false)).toContain('09:45 AM');
    expect(joinErrorMessage(conflict({ code: 'join_closed' }), false)).toBe('The time to join this consultation has passed.');
    expect(joinErrorMessage(conflict({ code: 'no_link' }), false)).toContain('has not added the meeting link');
    expect(joinErrorMessage(conflict({ code: 'no_link' }), true)).toContain('Add the Zoom meeting link');
    expect(joinErrorMessage(conflict({ title: 'This consultation is no longer open for joining.' }), false)).toBe('This consultation is no longer open for joining.');
  });
});

describe('ConsultationTypeTag', () => {
  it('labels online and in-person appointments', async () => {
    await TestBed.configureTestingModule({ imports: [ConsultationTypeTag] }).compileComponents();
    const f = TestBed.createComponent(ConsultationTypeTag);
    f.componentRef.setInput('type', 'Online'); f.detectChanges();
    expect((f.nativeElement as HTMLElement).textContent).toContain('Online');
    f.componentRef.setInput('type', 'InPerson'); f.detectChanges();
    expect((f.nativeElement as HTMLElement).textContent).toContain('In-person');
  });
});

describe('JoinOnline', () => {
  async function render(a: Appointment, role: 'Patient' | 'Doctor' = 'Patient') {
    await TestBed.configureTestingModule({ imports: [JoinOnline], providers }).compileComponents();
    signIn(role);
    const f = TestBed.createComponent(JoinOnline);
    f.componentRef.setInput('appointment', a);
    f.detectChanges();
    return { f, el: f.nativeElement as HTMLElement, http: TestBed.inject(HttpTestingController) };
  }
  const joinButton = (el: HTMLElement) => Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes('Join Online Consultation'));

  it('renders nothing for in-person appointments', async () => {
    const { el } = await render(appointment());
    expect(el.textContent?.trim()).toBe('');
  });

  it('shows link availability and joins through the server, opening the link safely in a new tab (payment pending)', async () => {
    const { f, el, http } = await render(onlineNow({ paymentStatus: 'Pending' }));
    expect(el.textContent).toContain('You can join now');
    expect(el.textContent).toContain('Meeting link ready');
    joinButton(el)!.click();

    const req = http.expectOne('/api/appointments/5/join');
    expect(req.request.method).toBe('POST');
    const info: JoinInfo = { appointmentId: 5, url: TEST_MEETING_URL, provider: 'Zoom (external)', opensAt: iso(-10), closesAt: iso(65),
      paymentStatus: 'Pending', notice: 'This opens an external Zoom meeting. Medora does not host or record the video.' };
    req.flush(info);
    await tick(); f.detectChanges(); await f.whenStable();

    const link = document.querySelector('a.open') as HTMLAnchorElement;
    expect(link).not.toBeNull();
    expect(link.getAttribute('href')).toBe(TEST_MEETING_URL);
    expect(link.getAttribute('target')).toBe('_blank');
    expect(link.getAttribute('rel')).toContain('noopener');
    expect(link.getAttribute('rel')).toContain('noreferrer');
    expect(document.body.textContent).toContain('Your payment is still pending. You can still join');
    expect(document.body.textContent).toContain('does not record attendance');
    // The link is never written to browser storage.
    expect(JSON.stringify({ ...localStorage })).not.toContain('zoom.us');
    expect(JSON.stringify({ ...sessionStorage })).not.toContain('zoom.us');

    link.addEventListener('click', (e) => e.preventDefault()); // keep the test runner on this page
    link.click();
    await tick(); f.detectChanges();
    expect(document.querySelector('a.open')).toBeNull(); // dropped from memory after the click
    http.verify();
  });

  it('shows the server reason when joining is refused', async () => {
    const { f, el, http } = await render(onlineNow({ hasMeetingLink: false, joinOpensAt: iso(30), joinClosesAt: iso(90) }));
    expect(el.textContent).toContain('Join opens');
    expect(el.textContent).toContain('Waiting for the meeting link');
    joinButton(el)!.click();
    http.expectOne('/api/appointments/5/join').flush(
      { title: 'You can join from …', code: 'join_not_open', opensAt: '2026-12-08T09:45:00+05:30', closesAt: '2026-12-08T10:45:00+05:30' },
      { status: 409, statusText: 'Conflict' });
    await tick(); f.detectChanges();
    expect(el.querySelector('[role=alert]')?.textContent).toContain('too early to join');
    expect(document.querySelector('a.open')).toBeNull();
  });

  it('lets the doctor join too, with a doctor-specific no-link message', async () => {
    const { f, el, http } = await render(onlineNow({ hasMeetingLink: false }), 'Doctor');
    joinButton(el)!.click();
    http.expectOne('/api/appointments/5/join').flush({ title: 'x', code: 'no_link', opensAt: iso(-10), closesAt: iso(65) }, { status: 409, statusText: 'Conflict' });
    await tick(); f.detectChanges();
    expect(el.querySelector('[role=alert]')?.textContent).toContain('Add the Zoom meeting link');
  });

  // Phase 6 regression: the doctor's page showed "Meeting link ready" together with an old "Add the Zoom meeting link…
  // first" error from a Join attempt made before the link was added.
  it('clears an old no-link error once the link is added, and when it is removed again', async () => {
    const before = onlineNow({ hasMeetingLink: false });
    const { f, el, http } = await render(before, 'Doctor');
    joinButton(el)!.click();
    http.expectOne('/api/appointments/5/join').flush({ title: 'x', code: 'no_link', opensAt: iso(-10), closesAt: iso(65) }, { status: 409, statusText: 'Conflict' });
    await tick(); f.detectChanges();
    expect(el.querySelector('[role=alert]')?.textContent).toContain('Add the Zoom meeting link');

    f.componentRef.setInput('appointment', { ...before, hasMeetingLink: true }); f.detectChanges();
    expect(el.textContent).toContain('Meeting link ready');
    expect(el.querySelector('[role=alert]')).toBeNull();
    expect(el.textContent).not.toContain('Add the Zoom meeting link');

    f.componentRef.setInput('appointment', { ...before, hasMeetingLink: false }); f.detectChanges();
    expect(el.querySelector('[role=alert]')).toBeNull(); // an old error does not come back either
    http.verify();
  });

  it('clears an old join error when the appointment status or time changes', async () => {
    const a = onlineNow({ hasMeetingLink: true, joinOpensAt: iso(30), joinClosesAt: iso(90) });
    const { f, el, http } = await render(a);
    joinButton(el)!.click();
    http.expectOne('/api/appointments/5/join').flush({ title: 'x', code: 'join_not_open', opensAt: iso(30), closesAt: iso(90) }, { status: 409, statusText: 'Conflict' });
    await tick(); f.detectChanges();
    expect(el.querySelector('[role=alert]')?.textContent).toContain('too early');
    f.componentRef.setInput('appointment', { ...a, startAt: iso(120) }); f.detectChanges(); // rescheduled
    expect(el.querySelector('[role=alert]')).toBeNull();
  });

  it('keeps a genuine server error visible while nothing has changed', async () => {
    const { f, el, http } = await render(onlineNow());
    joinButton(el)!.click();
    http.expectOne('/api/appointments/5/join').flush({ title: 'This consultation is no longer open for joining.' }, { status: 409, statusText: 'Conflict' });
    await tick(); f.detectChanges();
    f.detectChanges();
    expect(el.querySelector('[role=alert]')?.textContent).toContain('no longer open for joining');
  });

  it('offers no join action for cancelled, completed, no-show or expired consultations', async () => {
    for (const a of [onlineNow({ status: 'Cancelled' }), onlineNow({ status: 'Completed' }), onlineNow({ status: 'NoShow' }),
      onlineNow({ joinOpensAt: iso(-120), joinClosesAt: iso(-5) })]) {
      TestBed.resetTestingModule();
      const { el } = await render(a);
      expect(joinButton(el)).toBeUndefined();
    }
  });
});

describe('MeetingLinkManager', () => {
  async function render(role: 'Doctor' | 'Admin', a: Appointment = onlineNow({ hasMeetingLink: true })) {
    await TestBed.configureTestingModule({ imports: [MeetingLinkManager], providers }).compileComponents();
    signIn(role);
    const f = TestBed.createComponent(MeetingLinkManager);
    f.componentRef.setInput('appointment', a);
    const changes: boolean[] = [];
    f.componentInstance.changed.subscribe((v) => changes.push(v));
    f.detectChanges();
    return { f, el: f.nativeElement as HTMLElement, http: TestBed.inject(HttpTestingController), changes };
  }
  const button = (el: HTMLElement, text: string) => Array.from(el.querySelectorAll('button')).find((b) => b.textContent?.includes(text));

  it('lets the doctor see, replace and validate their own link, with hosting instructions', async () => {
    const { f, el, http, changes } = await render('Doctor');
    http.expectOne('/api/appointments/5/meeting-link').flush({ appointmentId: 5, hasLink: true, host: 'zoom.us', updatedAt: iso(-60), url: TEST_MEETING_URL });
    await tick(); f.detectChanges(); await f.whenStable(); f.detectChanges();
    expect(el.textContent).toContain('Link added');
    expect(el.textContent).toContain('your own Zoom account');
    expect(el.textContent).toContain('Never paste your Zoom password');
    expect((el.querySelector('input') as HTMLInputElement).value).toBe(TEST_MEETING_URL);

    const input = el.querySelector('input') as HTMLInputElement;
    input.value = 'https://example.com/not-zoom'; input.dispatchEvent(new Event('input')); f.detectChanges();
    button(el, 'Replace link')!.click();
    const put = http.expectOne('/api/appointments/5/meeting-link');
    expect(put.request.method).toBe('PUT');
    expect(put.request.body).toEqual({ url: 'https://example.com/not-zoom' });
    put.flush({ type: 'validation', title: 'One or more validation errors occurred.', errors: { url: ['Use a Zoom participant invitation link (https://zoom.us/j/…).'] } },
      { status: 400, statusText: 'Bad Request' });
    await tick(); f.detectChanges();
    expect(el.querySelector('[role=alert]')?.textContent).toContain('Use a Zoom participant invitation link');
    expect(changes).toEqual([]);
  });

  it('lets the Admin add, replace and remove the link but never shows it', async () => {
    const { f, el, http, changes } = await render('Admin');
    http.expectOne('/api/appointments/5/meeting-link').flush({ appointmentId: 5, hasLink: true, host: 'zoom.us', updatedAt: iso(-60), url: null });
    await tick(); f.detectChanges(); await f.whenStable(); f.detectChanges();
    expect(el.textContent).toContain('Link added');
    expect(el.textContent).toContain('never shown to Admin');
    expect((el.querySelector('input') as HTMLInputElement).value).toBe('');
    expect(el.innerHTML).not.toContain('1234567890'); // the meeting ID of the stored link never appears

    const input = el.querySelector('input') as HTMLInputElement;
    input.value = TEST_MEETING_URL; input.dispatchEvent(new Event('input')); f.detectChanges();
    button(el, 'Replace link')!.click();
    http.expectOne('/api/appointments/5/meeting-link').flush({ appointmentId: 5, hasLink: true, host: 'zoom.us', updatedAt: iso(0), url: null });
    await tick(); f.detectChanges(); await f.whenStable(); f.detectChanges();
    expect((el.querySelector('input') as HTMLInputElement).value).toBe(''); // cleared again after saving
    expect(el.innerHTML).not.toContain('1234567890');
    expect(changes).toEqual([true]);

    (f.componentInstance as unknown as { remove(): Promise<void> }).remove();
    const del = http.expectOne('/api/appointments/5/meeting-link');
    expect(del.request.method).toBe('DELETE');
    del.flush(null, { status: 204, statusText: 'No Content' });
    await tick(); f.detectChanges();
    expect(el.textContent).toContain('No link yet');
    expect(changes).toEqual([true, false]);
    http.verify();
  });

  it('clears an old save error after a successful save and when the appointment status changes', async () => {
    const a = onlineNow({ hasMeetingLink: false });
    const { f, el, http } = await render('Doctor', a);
    http.expectOne('/api/appointments/5/meeting-link').flush({ appointmentId: 5, hasLink: false, host: null, updatedAt: null, url: null });
    await tick(); f.detectChanges(); await f.whenStable(); f.detectChanges();
    const input = el.querySelector('input') as HTMLInputElement;
    input.value = 'https://example.com/x'; input.dispatchEvent(new Event('input')); f.detectChanges();
    button(el, 'Save link')!.click();
    http.expectOne('/api/appointments/5/meeting-link').flush({ title: 'Only Zoom meeting links are allowed.' }, { status: 400, statusText: 'Bad Request' });
    await tick(); f.detectChanges();
    expect(el.querySelector('[role=alert]')?.textContent).toContain('Only Zoom meeting links');

    input.value = TEST_MEETING_URL; input.dispatchEvent(new Event('input')); f.detectChanges();
    button(el, 'Save link')!.click();
    http.expectOne('/api/appointments/5/meeting-link').flush({ appointmentId: 5, hasLink: true, host: 'zoom.us', updatedAt: iso(0), url: TEST_MEETING_URL });
    await tick(); f.detectChanges();
    expect(el.querySelector('[role=alert]')).toBeNull();

    (f.componentInstance as unknown as { remove(): Promise<void> }).remove();
    http.expectOne('/api/appointments/5/meeting-link').flush({ title: 'Something went wrong.' }, { status: 500, statusText: 'Server Error' });
    await tick(); f.detectChanges();
    expect(el.querySelector('[role=alert]')).not.toBeNull(); // genuine error shown
    f.componentRef.setInput('appointment', { ...a, status: 'Completed' }); f.detectChanges();
    expect(el.querySelector('[role=alert]')).toBeNull(); // no longer relevant once completed
  });

  it('does not offer link editing once the appointment is no longer confirmed', async () => {
    const { f, el, http } = await render('Doctor', onlineNow({ status: 'Completed', hasMeetingLink: false }));
    http.expectOne('/api/appointments/5/meeting-link').flush({ appointmentId: 5, hasLink: false, host: null, updatedAt: null, url: null });
    await tick(); f.detectChanges();
    expect(el.querySelector('input')).toBeNull();
    expect(el.textContent).toContain('only while the appointment is confirmed');
  });
});
