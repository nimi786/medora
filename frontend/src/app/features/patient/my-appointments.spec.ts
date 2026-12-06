import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { en_US, provideNzI18n } from 'ng-zorro-antd/i18n';
import { AuthService } from '../../core/auth.service';
import { appointment, onlineNow } from '../../testing/fixtures';
import { MyAppointments } from './my-appointments';

// Phase 5: patients see the consultation type and the online join state next to the existing payment actions.
describe('MyAppointments — online consultations', () => {
  it('shows type, link availability and Join for online, and keeps payment and in-person behaviour', async () => {
    await TestBed.configureTestingModule({
      imports: [MyAppointments],
      providers: [provideRouter([]), provideNzI18n(en_US), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    TestBed.inject(AuthService).user.set({ id: 'p1', email: 'patient@example.test', firstName: 'Test', lastName: 'Patient', role: 'Patient' });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(MyAppointments);
    f.detectChanges();
    http.expectOne((r) => r.url === '/api/appointments').flush([
      onlineNow({ id: 1, reference: 'MED-ON', paymentStatus: 'Pending' }),
      appointment({ id: 2, reference: 'MED-IN' }),
      onlineNow({ id: 3, reference: 'MED-CX', status: 'Cancelled', hasMeetingLink: false }),
    ]);
    await new Promise((resolve) => setTimeout(resolve)); f.detectChanges();
    const cards = Array.from((f.nativeElement as HTMLElement).querySelectorAll('article')).map((c) => c as HTMLElement);
    const [online, inPerson, cancelled] = cards;

    expect(online.textContent).toContain('Online');
    expect(online.textContent).toContain('Meeting link ready');
    expect(online.textContent).toContain('Join Online Consultation');
    expect(online.textContent).toContain('Pay (simulated)'); // joining does not require payment first; payment stays visible

    expect(inPerson.textContent).toContain('In-person');
    expect(inPerson.querySelector('m-join-online')).toBeNull();

    expect(cancelled.textContent).toContain('there is no meeting to join');
    expect(cancelled.textContent).not.toContain('Join Online Consultation');
    http.verify();
  });
});
