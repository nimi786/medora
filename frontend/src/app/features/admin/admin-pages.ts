import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { FormsModule, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzMessageService } from 'ng-zorro-antd/message';
import { NzModalModule } from 'ng-zorro-antd/modal';
import { NzPopconfirmModule } from 'ng-zorro-antd/popconfirm';
import { NzTableModule } from 'ng-zorro-antd/table';
import { ClinicDatePipe, LkrPipe, todayIso } from '../../core/format';
import { problemMessage } from '../../core/http';
import { Appointment, DoctorSummary, OutboundMessage, Patient, Specialization } from '../../core/models';
import { EmptyState, StatCard, StatusTag } from '../../shared/ui/bits';
import { ConsultationTypeTag, MeetingLinkManager } from '../../shared/ui/consultation';

const COMMON = [FormsModule, NzButtonModule, NzInputModule, NzTableModule, NzPopconfirmModule];

/**
 * Shared row actions for the Admin (check-in, cash payment, reminder, cancel, reschedule, online meeting link).
 * Online consultations (D17): no check-in, and the Admin can add, replace or remove the Zoom link but never sees it
 * and has no Join action.
 */
abstract class AppointmentActions {
  protected readonly http = inject(HttpClient);
  protected readonly msg = inject(NzMessageService);
  protected readonly today = todayIso();
  protected abstract reload(): Promise<void>;
  /** The online appointment whose meeting link dialog is open. */
  protected readonly linkFor = signal<Appointment | null>(null);
  private linkChanged = false;

  protected markLinkChanged(): void { this.linkChanged = true; }
  protected async closeLink(): Promise<void> {
    this.linkFor.set(null);
    if (this.linkChanged) { this.linkChanged = false; await this.reload(); }
  }

  protected isToday(a: Appointment): boolean { return a.startAt.slice(0, 10) === this.today; }

  protected async act(a: Appointment, action: 'check-in' | 'payments/cash' | 'reminders' | 'no-show', ok: string): Promise<void> {
    try { await firstValueFrom(this.http.post(`/api/appointments/${a.id}/${action}`, {})); this.msg.success(ok); await this.reload(); }
    catch (e) { this.msg.error(problemMessage(e)); }
  }

  protected async cancel(a: Appointment): Promise<void> {
    try { await firstValueFrom(this.http.post(`/api/appointments/${a.id}/cancel`, { reason: 'Cancelled by clinic' })); this.msg.success('Appointment cancelled; patient notified.'); await this.reload(); }
    catch (e) { this.msg.error(problemMessage(e)); }
  }
}

const ACTIONS_TEMPLATE = `
  <div class="m-actions">
    @if (a.status === 'Confirmed' && isToday(a) && a.consultationType === 'InPerson') { <button nz-button nzSize="small" nzType="primary" (click)="act(a, 'check-in', 'Patient checked in; doctor notified.')">Check in</button> }
    @if (a.status === 'Confirmed' && a.consultationType === 'Online') {
      <button nz-button nzSize="small" class="m-btn-secondary" (click)="linkFor.set(a)">{{ a.hasMeetingLink ? 'Replace link' : 'Add link' }}</button> }
    @if (a.paymentStatus === 'Pending' && a.status !== 'Cancelled' && a.status !== 'NoShow') {
      <button nz-button nzSize="small" class="m-btn-secondary" nz-popconfirm [nzPopconfirmTitle]="'Record cash payment of LKR ' + a.doctor.fee + '?'" (nzOnConfirm)="act(a, 'payments/cash', 'Cash payment recorded.')">Record payment</button> }
    @if (a.status === 'Confirmed') {
      <button nz-button nzSize="small" class="m-btn-secondary" (click)="act(a, 'reminders', 'Reminder sent (simulated email/SMS).')">Remind</button>
      <a nz-button nzSize="small" class="m-btn-secondary" [routerLink]="['/admin/book', a.doctor.id]" [queryParams]="{ reschedule: a.id }">Reschedule</a>
      <button nz-button nzSize="small" class="m-btn-danger" nz-popconfirm nzPopconfirmTitle="Cancel this appointment? Paid fees are refunded (simulated)." (nzOnConfirm)="cancel(a)">Cancel</button>
    }
  </div>`;

/** Type badge plus link availability for confirmed online consultations (never the link itself). */
const TYPE_CELL = `<div class="type"><m-consultation-type [type]="a.consultationType" />
  @if (a.consultationType === 'Online' && a.status === 'Confirmed') {
    @if (a.hasMeetingLink) { <span class="m-tag ok">Link added</span> } @else { <span class="m-tag warn">No link yet</span> } }</div>`;

/** Add / replace / remove the meeting link. The server never returns the link to the Admin. */
const LINK_MODAL = `
  <nz-modal [nzVisible]="!!linkFor()" nzTitle="Online consultation meeting link" [nzFooter]="null" (nzOnCancel)="closeLink()">
    <ng-container *nzModalContent>
      @if (linkFor(); as a) {
        <p class="m-muted">{{ a.patient.name }} with {{ a.doctor.name }} · {{ a.startAt | clinic }}</p>
        <m-meeting-link [appointment]="a" (changed)="markLinkChanged()" />
      }
    </ng-container>
  </nz-modal>`;

// ---------------------------------------------------------------- Admin dashboard (today's board)
interface AdminDash {
  total: number; awaitingArrival: number; checkedIn: number; completed: number; cancelled: number; unpaid: number; revenueToday: number;
  activeDoctors: number; patients: number; onlineToday: number; onlineWithoutLink: number; today: Appointment[];
}

@Component({
  selector: 'm-admin-dashboard',
  imports: [...COMMON, RouterLink, ClinicDatePipe, LkrPipe, StatusTag, EmptyState, StatCard, NzModalModule, ConsultationTypeTag, MeetingLinkManager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head"><div><h1 class="m-page-title">Today at the Clinic</h1><p class="m-page-sub">{{ today | clinic: 'EEEE, d MMMM y' }} · arrivals, payments and check-in.</p></div>
      <div class="m-actions"><a nz-button nzType="primary" routerLink="/admin/book">+ Book Appointment</a>
        <a nz-button class="m-btn-secondary" routerLink="/admin/patients" [queryParams]="{ create: 1 }">Register patient</a></div></div>
    <div class="m-grid">
      <m-stat icon="calendar" label="Appointments Today" [value]="d()?.total ?? '–'" />
      <m-stat icon="user" label="Awaiting Arrival (in-person)" [value]="d()?.awaitingArrival ?? '–'" />
      <m-stat icon="check" label="Checked In / Completed" [value]="d() ? d()!.checkedIn + ' / ' + d()!.completed : '–'" />
      <m-stat icon="pulse" label="Collected Today" [value]="d() ? (d()!.revenueToday | lkr) : '–'" />
    </div>
    <section>
      <h2 class="m-section-title">Today's Appointments <span class="m-muted small">{{ d()?.unpaid ?? 0 }} unpaid</span>
        @if (d()?.onlineToday) { <span class="m-muted small" data-test="online-today">· {{ d()!.onlineToday }} online
          @if (d()!.onlineWithoutLink) { · <span class="m-tag warn">{{ d()!.onlineWithoutLink }} without a meeting link</span> }</span> }</h2>
      @if (d()?.today?.length) {
        <div class="m-card m-table-wrap"><nz-table [nzData]="d()!.today" [nzShowPagination]="false" nzSize="middle">
          <thead><tr><th>Time</th><th>Patient</th><th>Doctor</th><th>Type</th><th>Status</th><th>Payment</th><th>Actions</th></tr></thead>
          <tbody>@for (a of d()!.today; track a.id) {
            <tr><td>{{ a.startAt | clinic: 'hh:mm a' }}</td><td>{{ a.patient.name }}<div class="m-muted small">{{ a.reference }}</div></td>
              <td>{{ a.doctor.name }}</td><td>${TYPE_CELL}</td><td><m-status [value]="a.status" /></td><td><m-status [value]="a.paymentStatus" /></td>
              <td>${ACTIONS_TEMPLATE}</td></tr>
          }</tbody></nz-table></div>
      } @else if (d()) { <m-empty text="No appointments today." /> }
    </section>
    ${LINK_MODAL}`,
  styles: `:host { display: contents; } .small { font-size: 13px; font-weight: 400; }
    .type { display: flex; gap: 6px; flex-wrap: wrap; align-items: center; }`,
})
export class AdminDashboard extends AppointmentActions implements OnInit {
  protected readonly d = signal<AdminDash | null>(null);
  ngOnInit(): void { void this.reload(); }
  protected async reload(): Promise<void> { this.d.set(await firstValueFrom(this.http.get<AdminDash>('/api/dashboard/admin'))); }
}

// ---------------------------------------------------------------- All appointments (filters)
@Component({
  selector: 'm-admin-appointments',
  imports: [...COMMON, RouterLink, ClinicDatePipe, StatusTag, EmptyState, NzModalModule, ConsultationTypeTag, MeetingLinkManager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head"><div><h1 class="m-page-title">Appointments</h1><p class="m-page-sub">Search, check in, record payments, reschedule and cancel.</p></div>
      <a nz-button nzType="primary" routerLink="/admin/book">+ Book Appointment</a></div>
    <div class="m-card filters">
      <label>Date<input nz-input type="date" [(ngModel)]="date" (ngModelChange)="reload()" /></label>
      <label>Doctor<select nz-input [(ngModel)]="doctorId" (ngModelChange)="reload()"><option [ngValue]="null">All doctors</option>
        @for (d of doctors(); track d.id) { <option [ngValue]="d.id">{{ d.name }}</option> }</select></label>
      <label>Status<select nz-input [(ngModel)]="status" (ngModelChange)="reload()"><option value="">All</option>
        @for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }</select></label>
      <label class="grow">Search<input nz-input placeholder="Patient, doctor or MED-reference" [(ngModel)]="q" (ngModelChange)="reload()" /></label>
      <button nz-button class="m-btn-secondary" (click)="date = ''; doctorId = null; status = ''; q = ''; reload()">Clear</button>
    </div>
    @if (items().length) {
      <div class="m-card m-table-wrap"><nz-table [nzData]="items()" [nzPageSize]="15" nzSize="middle">
        <thead><tr><th>Date &amp; time</th><th>Patient</th><th>Doctor</th><th>Type</th><th>Status</th><th>Payment</th><th>Actions</th></tr></thead>
        <tbody>@for (a of items(); track a.id) {
          <tr><td>{{ a.startAt | clinic: 'EEE d MMM · hh:mm a' }}<div class="m-muted small">{{ a.reference }} · {{ a.channel }}</div></td>
            <td>{{ a.patient.name }}<div class="m-muted small">{{ a.patient.phone }}</div></td><td>{{ a.doctor.name }}</td>
            <td>${TYPE_CELL}</td><td><m-status [value]="a.status" /></td><td><m-status [value]="a.paymentStatus" /></td><td>${ACTIONS_TEMPLATE}</td></tr>
        }</tbody></nz-table></div>
    } @else { <m-empty text="No appointments match these filters." /> }
    ${LINK_MODAL}`,
  styles: `:host { display: contents; } .small { font-size: 12px; } .type { display: flex; gap: 6px; flex-wrap: wrap; align-items: center; }
    .filters { padding: 16px; display: flex; gap: 12px; flex-wrap: wrap; align-items: flex-end; }
    .filters label { display: flex; flex-direction: column; gap: 6px; font-size: 14px; font-weight: 500; min-width: 160px; } .grow { flex: 1; }`,
})
export class AdminAppointments extends AppointmentActions implements OnInit {
  protected readonly statuses = ['Confirmed', 'CheckedIn', 'Completed', 'Cancelled', 'NoShow'];
  protected date = todayIso(); protected doctorId: number | null = null; protected status = ''; protected q = '';
  protected readonly items = signal<Appointment[]>([]);
  protected readonly doctors = signal<DoctorSummary[]>([]);
  private timer?: ReturnType<typeof setTimeout>;
  async ngOnInit(): Promise<void> {
    this.doctors.set(await firstValueFrom(this.http.get<DoctorSummary[]>('/api/doctors')));
    await this.load();
  }
  protected reload(): Promise<void> { clearTimeout(this.timer); return new Promise((r) => (this.timer = setTimeout(() => void this.load().then(r), 200))); }
  private async load(): Promise<void> {
    const params: Record<string, string> = {};
    if (this.date) params['date'] = this.date; else params['scope'] = 'upcoming';
    if (this.doctorId) params['doctorId'] = String(this.doctorId);
    if (this.status) params['status'] = this.status;
    if (this.q.trim()) params['q'] = this.q.trim();
    this.items.set(await firstValueFrom(this.http.get<Appointment[]>('/api/appointments', { params })));
  }
}

// ---------------------------------------------------------------- Patients
@Component({
  selector: 'm-admin-patients',
  imports: [...COMMON, RouterLink, EmptyState, ReactiveFormsModule, NzModalModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head"><div><h1 class="m-page-title">Patients</h1><p class="m-page-sub">Register walk-in patients and manage non-clinical details.</p></div>
      <div class="m-actions"><input nz-input placeholder="Search name, email or phone" [(ngModel)]="q" (ngModelChange)="load()" style="max-width:260px" />
        <button nz-button nzType="primary" (click)="openForm(null)">+ Register patient</button></div></div>
    @if (items().length) {
      <div class="m-card m-table-wrap"><nz-table [nzData]="items()" [nzPageSize]="15" nzSize="middle">
        <thead><tr><th>Name</th><th>Email</th><th>Phone</th><th>Account</th><th>Actions</th></tr></thead>
        <tbody>@for (p of items(); track p.id) {
          <tr><td>{{ p.firstName }} {{ p.lastName }}</td><td>{{ p.email }}</td><td>{{ p.phone || '—' }}</td>
            <td>@if (!p.isActive) { <span class="m-tag danger">Deactivated</span> } @else { <span class="m-tag ok">Active</span> }</td>
            <td><div class="m-actions">
              <a nz-button nzSize="small" nzType="primary" routerLink="/admin/book" [queryParams]="{ patientId: p.id }">Book</a>
              <button nz-button nzSize="small" class="m-btn-secondary" (click)="openForm(p)">Edit</button>
              @if (p.isActive) { <button nz-button nzSize="small" class="m-btn-danger" nz-popconfirm nzPopconfirmTitle="Deactivate this patient account? They will be signed out immediately." (nzOnConfirm)="setActive(p, false)">Deactivate</button> }
              @else { <button nz-button nzSize="small" class="m-btn-secondary" (click)="setActive(p, true)">Activate</button> }
            </div></td></tr>
        }</tbody></nz-table></div>
    } @else { <m-empty text="No patients found." /> }

    <nz-modal [nzVisible]="formOpen()" [nzTitle]="editing() ? 'Edit patient' : 'Register walk-in patient'" [nzFooter]="null" (nzOnCancel)="formOpen.set(false)">
      <ng-container *nzModalContent>
        <form [formGroup]="form" (ngSubmit)="save()" class="grid" novalidate>
          <label>First name *<input nz-input formControlName="firstName" /></label>
          <label>Last name *<input nz-input formControlName="lastName" /></label>
          @if (!editing()) { <label class="wide">Email *<input nz-input type="email" formControlName="email" /></label> }
          <label>Mobile<input nz-input formControlName="phone" placeholder="+94 77 123 4567" /></label>
          <label>Date of birth<input nz-input type="date" formControlName="dateOfBirth" /></label>
          <label>Gender<select nz-input formControlName="gender"><option value="">—</option><option>Female</option><option>Male</option><option>Other</option></select></label>
          <label>NIC<input nz-input formControlName="nic" /></label>
          <label class="wide">Address<input nz-input formControlName="address" /></label>
          <label class="wide">Emergency contact<input nz-input formControlName="emergencyContact" /></label>
          @if (error()) { <p class="m-error wide">{{ error() }}</p> }
          <div class="wide"><button nz-button nzType="primary" nzBlock>Save</button></div>
          @if (!editing()) { <p class="m-muted wide">The patient can later sign in online by using "Forgot password" with this email.</p> }
        </form>
      </ng-container>
    </nz-modal>`,
  styles: `:host { display: contents; } .grid { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
    .grid label { display: flex; flex-direction: column; gap: 6px; font-size: 14px; font-weight: 500; } .wide { grid-column: 1 / -1; }`,
})
export class AdminPatients implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly msg = inject(NzMessageService);
  readonly create = input<string | undefined>();
  protected q = '';
  protected readonly items = signal<Patient[]>([]);
  protected readonly formOpen = signal(false);
  protected readonly editing = signal<Patient | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(NonNullableFormBuilder).group({
    firstName: ['', Validators.required], lastName: ['', Validators.required], email: ['', Validators.email], phone: [''],
    dateOfBirth: [''], gender: [''], nic: [''], address: [''], emergencyContact: [''],
  });
  ngOnInit(): void { void this.load(); if (this.create()) this.openForm(null); }
  protected async load(): Promise<void> { this.items.set(await firstValueFrom(this.http.get<Patient[]>('/api/patients', { params: this.q ? { q: this.q } : {} }))); }
  protected openForm(p: Patient | null): void {
    this.editing.set(p); this.error.set(null);
    this.form.reset({ firstName: p?.firstName ?? '', lastName: p?.lastName ?? '', email: p?.email ?? '', phone: p?.phone ?? '', dateOfBirth: p?.dateOfBirth ?? '',
      gender: p?.gender ?? '', nic: p?.nic ?? '', address: p?.address ?? '', emergencyContact: p?.emergencyContact ?? '' });
    this.formOpen.set(true);
  }
  protected async save(): Promise<void> {
    const v = this.form.getRawValue();
    const body = { ...v, phone: v.phone || null, dateOfBirth: v.dateOfBirth || null, gender: v.gender || null, nic: v.nic || null, email: this.editing() ? null : v.email };
    try {
      if (this.editing()) await firstValueFrom(this.http.put(`/api/patients/${this.editing()!.id}`, body));
      else await firstValueFrom(this.http.post('/api/patients', body));
      this.formOpen.set(false); this.msg.success('Patient saved.'); await this.load();
    } catch (e) { this.error.set(problemMessage(e)); }
  }
  protected async setActive(p: Patient, active: boolean): Promise<void> {
    try { await firstValueFrom(this.http.post(`/api/users/${p.userId}/${active ? 'activate' : 'deactivate'}`, {})); await this.load(); }
    catch (e) { this.msg.error(problemMessage(e)); }
  }
}

// ---------------------------------------------------------------- Doctors
@Component({
  selector: 'm-admin-doctors',
  imports: [...COMMON, RouterLink, ClinicDatePipe, LkrPipe, ReactiveFormsModule, NzModalModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head"><div><h1 class="m-page-title">Doctors</h1><p class="m-page-sub">Doctor information, fees, schedules and accounts.</p></div>
      <button nz-button nzType="primary" (click)="openForm(null)">+ Add doctor</button></div>
    <div class="m-card m-table-wrap"><nz-table [nzData]="items()" [nzShowPagination]="false" nzSize="middle">
      <thead><tr><th>Doctor</th><th>Specialization</th><th>Fee</th><th>Next available</th><th>Account</th><th>Actions</th></tr></thead>
      <tbody>@for (d of items(); track d.id) {
        <tr><td>{{ d.name }}<div class="m-muted small">{{ d.email }}</div></td><td>{{ d.title }}</td><td>{{ d.consultationFee | lkr }}</td>
          <td>{{ d.nextAvailable ? (d.nextAvailable | clinic: 'EEE d MMM, hh:mm a') : '—' }}</td>
          <td>@if (!d.isActive) { <span class="m-tag danger">Deactivated</span> } @else if (d.invitationPending) { <span class="m-tag warn">Invitation pending</span> } @else { <span class="m-tag ok">Active</span> }</td>
          <td><div class="m-actions">
            <a nz-button nzSize="small" class="m-btn-secondary" [routerLink]="['/admin/doctors', d.id, 'schedule']">Schedule</a>
            <button nz-button nzSize="small" class="m-btn-secondary" (click)="openForm(d)">Edit</button>
            @if (d.invitationPending) { <button nz-button nzSize="small" class="m-btn-secondary" (click)="resend(d)">Resend invite</button> }
            <button nz-button nzSize="small" [class]="d.isActive ? 'm-btn-danger' : 'm-btn-secondary'" (click)="toggle(d)">{{ d.isActive ? 'Deactivate' : 'Activate' }}</button>
          </div></td></tr>
      }</tbody></nz-table></div>

    <nz-modal [nzVisible]="formOpen()" [nzTitle]="editing() ? 'Edit doctor' : 'Add doctor (sends invitation)'" [nzFooter]="null" (nzOnCancel)="formOpen.set(false)">
      <ng-container *nzModalContent>
        <form [formGroup]="form" (ngSubmit)="save()" class="grid" novalidate>
          <label>First name *<input nz-input formControlName="firstName" /></label>
          <label>Last name *<input nz-input formControlName="lastName" /></label>
          @if (!editing()) { <label class="wide">Email *<input nz-input type="email" formControlName="email" /></label> }
          <label>Specialization *<select nz-input formControlName="specializationId">@for (s of specs(); track s.id) { <option [ngValue]="s.id">{{ s.name }}</option> }</select></label>
          <label>Consultation fee (LKR) *<input nz-input type="number" min="0" step="100" formControlName="consultationFee" /></label>
          <label>Qualifications *<input nz-input formControlName="qualifications" /></label>
          <label>Years of experience<input nz-input type="number" min="0" max="70" formControlName="yearsExperience" /></label>
          <label>Room<input nz-input formControlName="room" /></label>
          <label>Phone<input nz-input formControlName="phone" /></label>
          <label class="wide">Biography<textarea nz-input formControlName="bio" maxlength="1000"></textarea></label>
          @if (error()) { <p class="m-error wide">{{ error() }}</p> }
          <div class="wide"><button nz-button nzType="primary" nzBlock>{{ editing() ? 'Save' : 'Create account and send invitation' }}</button></div>
          @if (!editing()) { <p class="m-muted wide">No password is needed here. The doctor receives a single-use invitation link (simulated email), activates the account and sets their own password once. The Admin never sees or sets doctors' passwords.</p> }
        </form>
      </ng-container>
    </nz-modal>`,
  styles: `:host { display: contents; } .small { font-size: 12px; } .grid { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
    .grid label { display: flex; flex-direction: column; gap: 6px; font-size: 14px; font-weight: 500; } .wide { grid-column: 1 / -1; }`,
})
export class AdminDoctors implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly msg = inject(NzMessageService);
  protected readonly items = signal<DoctorSummary[]>([]);
  protected readonly specs = signal<Specialization[]>([]);
  protected readonly formOpen = signal(false);
  protected readonly editing = signal<DoctorSummary | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly form = inject(NonNullableFormBuilder).group({
    firstName: ['', Validators.required], lastName: ['', Validators.required], email: [''], phone: [''], specializationId: [1],
    qualifications: ['', Validators.required], yearsExperience: [0], consultationFee: [2500], room: [''], bio: [''],
  });
  async ngOnInit(): Promise<void> { this.specs.set(await firstValueFrom(this.http.get<Specialization[]>('/api/specializations'))); await this.load(); }
  private async load(): Promise<void> { this.items.set(await firstValueFrom(this.http.get<DoctorSummary[]>('/api/doctors', { params: { includeInactive: true } }))); }
  protected openForm(d: DoctorSummary | null): void {
    this.editing.set(d); this.error.set(null);
    // The email is the invitation address, so it is required (and valid) only when creating an account.
    this.form.controls.email.setValidators(d ? [] : [Validators.required, Validators.email]);
    const [first, ...rest] = (d?.name.replace(/^Dr\.\s*/, '') ?? '').split(' ');
    this.form.reset({ firstName: first ?? '', lastName: rest.join(' '), email: '', phone: '', specializationId: d?.specializationId ?? 1,
      qualifications: d?.qualifications ?? '', yearsExperience: d?.yearsExperience ?? 0, consultationFee: d?.consultationFee ?? 2500, room: d?.room ?? '', bio: d?.bio ?? '' });
    this.formOpen.set(true);
  }
  protected async save(): Promise<void> {
    if (this.form.invalid) {
      this.error.set(this.form.controls.email.invalid ? 'Enter a valid email address for the invitation.' : 'Please fill in all required fields.');
      return;
    }
    const v = this.form.getRawValue();
    // Profile data only — the request has no password field (the doctor sets it when accepting the invitation).
    const body = { ...v, phone: v.phone || null, room: v.room || null, bio: v.bio || null, email: this.editing() ? null : v.email.trim() };
    try {
      if (this.editing()) await firstValueFrom(this.http.put(`/api/doctors/${this.editing()!.id}`, body));
      else { const r = await firstValueFrom(this.http.post<{ message: string }>('/api/doctors/invitations', body)); this.msg.success(r.message); }
      this.formOpen.set(false); await this.load();
    } catch (e) { this.error.set(problemMessage(e)); }
  }
  protected async resend(d: DoctorSummary): Promise<void> {
    try { await firstValueFrom(this.http.post(`/api/doctors/${d.id}/invitations/resend`, {})); this.msg.success('Invitation sent again (simulated email). Earlier invitation links no longer work.'); }
    catch (e) { this.msg.error(problemMessage(e)); }
  }
  protected async toggle(d: DoctorSummary): Promise<void> {
    if (!d.userId) return;
    try {
      await firstValueFrom(this.http.post(`/api/users/${d.userId}/${d.isActive ? 'deactivate' : 'activate'}`, {}));
      this.msg.success(d.isActive ? 'Doctor deactivated and signed out.' : 'Doctor activated.'); await this.load();
    } catch (e) { this.msg.error(problemMessage(e)); }
  }
}

// ---------------------------------------------------------------- Simulated message log
@Component({
  selector: 'm-message-log',
  imports: [...COMMON, ClinicDatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head"><div><h1 class="m-page-title">Message Log</h1><p class="m-page-sub">Email and SMS sent by Medora. <b>Delivery is simulated</b> — nothing leaves this computer.</p></div>
      <select nz-input [(ngModel)]="channel" (ngModelChange)="load()" style="max-width:180px"><option value="">All channels</option><option>Email</option><option>Sms</option></select></div>
    <div class="m-card m-table-wrap"><nz-table [nzData]="items()" [nzPageSize]="20" nzSize="middle">
      <thead><tr><th>Sent</th><th>Channel</th><th>To</th><th>Message</th><th>Provider</th></tr></thead>
      <tbody>@for (m of items(); track m.id) {
        <tr><td>{{ m.createdAt | clinic: 'd MMM, hh:mm a' }}</td><td>{{ m.channel }}</td><td>{{ m.recipient }}</td>
          <td><b>{{ m.subject }}</b><div class="body">{{ m.body }}</div></td><td><span class="m-tag warn">{{ m.provider }}</span></td></tr>
      }</tbody></nz-table></div>`,
  styles: `:host { display: contents; } .body { font-size: 13px; color: #475569; max-width: 520px; }`,
})
export class MessageLog implements OnInit {
  private readonly http = inject(HttpClient);
  protected channel = '';
  protected readonly items = signal<OutboundMessage[]>([]);
  ngOnInit(): void { void this.load(); }
  protected async load(): Promise<void> { this.items.set(await firstValueFrom(this.http.get<OutboundMessage[]>('/api/messages', { params: this.channel ? { channel: this.channel } : {} }))); }
}
