import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { en_US, provideNzI18n } from 'ng-zorro-antd/i18n';
import { AdminDoctors } from './admin-pages';

// Phase 3: the Admin creates a doctor with profile data only; the doctor sets the password via the invitation.
interface DoctorsView {
  form: { controls: Record<string, unknown>; patchValue(v: object): void };
  openForm(d: null): void;
  save(): Promise<void>;
  error(): string | null;
}

describe('AdminDoctors', () => {
  async function setup() {
    await TestBed.configureTestingModule({
      imports: [AdminDoctors],
      providers: [provideRouter([]), provideNzI18n(en_US), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(AdminDoctors);
    const http = TestBed.inject(HttpTestingController);
    fixture.detectChanges();
    http.expectOne('/api/specializations').flush([{ id: 2, name: 'Cardiology' }]);
    await fixture.whenStable();
    http.expectOne((r) => r.url === '/api/doctors').flush([]);
    await fixture.whenStable();
    return { view: fixture.componentInstance as unknown as DoctorsView, http };
  }

  it('has no password fields in the add-doctor form', async () => {
    const { view } = await setup();
    const names = Object.keys(view.form.controls);
    expect(names).toContain('email');
    expect(names.some((n) => /password|confirm/i.test(n))).toBe(false);
  });

  it('creates the doctor with one invitation request and no password', async () => {
    const { view, http } = await setup();
    view.openForm(null);
    view.form.patchValue({ firstName: 'Nadeesha', lastName: 'Perera', email: 'nadeesha@example.test', specializationId: 2, qualifications: 'MBBS' });
    const saving = view.save();

    const req = http.expectOne('/api/doctors/invitations');
    expect(req.request.method).toBe('POST');
    expect(req.request.body.email).toBe('nadeesha@example.test');
    expect(Object.keys(req.request.body).some((k) => /password|confirm/i.test(k))).toBe(false);
    req.flush({ id: 7, message: 'Doctor account created. An invitation has been sent to nadeesha@example.test (simulated email).' });
    await new Promise((resolve) => setTimeout(resolve)); // let save() reach the list reload
    http.expectOne((r) => r.url === '/api/doctors').flush([]);
    await saving;
    expect(view.error()).toBeNull();
    http.verify();
  });

  it('requires a valid invitation email before sending anything', async () => {
    const { view, http } = await setup();
    view.openForm(null);
    view.form.patchValue({ firstName: 'Nadeesha', lastName: 'Perera', email: 'not-an-email', qualifications: 'MBBS' });
    await view.save();
    expect(view.error()).toBe('Enter a valid email address for the invitation.');
    http.verify();
  });
});
