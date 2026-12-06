import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { FormsModule, NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzMessageService } from 'ng-zorro-antd/message';
import { NzPopconfirmModule } from 'ng-zorro-antd/popconfirm';
import { NzTableModule } from 'ng-zorro-antd/table';
import { AuthService } from '../../core/auth.service';
import { ClinicDatePipe, LkrPipe, greeting } from '../../core/format';
import { problemMessage } from '../../core/http';
import { Appointment, DoctorSummary, Leave, MedicalRecord, Patient, Session } from '../../core/models';
import { EmptyState, StatCard, StatusTag } from '../../shared/ui/bits';
import { ConsultationTypeTag, JoinOnline, MeetingLinkManager } from '../../shared/ui/consultation';

const COMMON = [NzButtonModule, NzTableModule, ClinicDatePipe];

// ---------------------------------------------------------------- Doctor dashboard
interface DoctorDash {
  doctorId: number; firstName: string; lastName: string; specialization: string; todayTotal: number; waiting: number; completed: number; upcomingWeek: number;
  onlineToday: number; onlineWithoutLink: number; today: Appointment[];
}

/** Type badge plus, for online consultations, whether the Zoom link has been added (never the link itself). */
const TYPE_CELL = `<m-consultation-type [type]="a.consultationType" />
  @if (a.consultationType === 'Online' && a.status === 'Confirmed') {
    @if (a.hasMeetingLink) { <span class="m-tag ok">Link added</span> } @else { <span class="m-tag warn">No link yet</span> } }`;

@Component({
  selector: 'm-doctor-dashboard',
  imports: [...COMMON, RouterLink, StatusTag, StatCard, EmptyState, ConsultationTypeTag],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head"><div><h1 class="m-page-title">{{ hello }}, Dr. {{ d()?.lastName }}</h1>
      <p class="m-page-sub">{{ d()?.specialization }} · Today's clinic at a glance.</p></div>
      <a nz-button nzType="primary" routerLink="/doctor/schedule">Manage availability</a></div>
    <div class="m-grid">
      <m-stat icon="calendar" label="Today's Appointments" [value]="d()?.todayTotal ?? '–'" />
      <m-stat icon="user" label="Waiting (checked in)" [value]="d()?.waiting ?? '–'" />
      <m-stat icon="check" label="Completed Today" [value]="d()?.completed ?? '–'" />
      <m-stat icon="activity" label="Next 7 Days" [value]="d()?.upcomingWeek ?? '–'" />
    </div>
    <section>
      <h2 class="m-section-title">Today's Appointments
        @if (d()?.onlineToday) { <span class="m-muted small" data-test="online-today">{{ d()!.onlineToday }} online
          @if (d()!.onlineWithoutLink) { · <span class="m-tag warn">{{ d()!.onlineWithoutLink }} without a meeting link</span> }</span> }</h2>
      @if (d()?.today?.length) {
        <div class="m-card m-table-wrap"><nz-table [nzData]="d()!.today" [nzShowPagination]="false" nzSize="middle">
          <thead><tr><th>Time</th><th>Patient</th><th>Type</th><th>Reason</th><th>Status</th><th></th></tr></thead>
          <tbody>@for (a of d()!.today; track a.id) {
            <tr><td>{{ a.startAt | clinic: 'hh:mm a' }}</td><td>{{ a.patient.name }}</td><td><div class="type">${TYPE_CELL}</div></td><td>{{ a.reason || '—' }}</td>
              <td><m-status [value]="a.status" /></td>
              <td><a nz-button nzSize="small" [nzType]="a.status === 'CheckedIn' ? 'primary' : 'default'" [routerLink]="['/doctor/consultation', a.id]">
                {{ a.status === 'Completed' ? 'View notes' : a.status === 'CheckedIn' ? 'Start consultation' : 'Open' }}</a></td></tr>
          }</tbody></nz-table></div>
      } @else if (d()) { <m-empty text="No appointments today." /> }
    </section>`,
  styles: `:host { display: contents; } .small { font-size: 13px; font-weight: 400; margin-left: 8px; }
    .type { display: flex; gap: 6px; flex-wrap: wrap; align-items: center; }`,
})
export class DoctorDashboard implements OnInit {
  private readonly http = inject(HttpClient);
  protected readonly d = signal<DoctorDash | null>(null);
  protected readonly hello = greeting();
  async ngOnInit(): Promise<void> { this.d.set(await firstValueFrom(this.http.get<DoctorDash>('/api/dashboard/doctor'))); }
}

// ---------------------------------------------------------------- Doctor appointments (by date)
@Component({
  selector: 'm-doctor-appointments',
  imports: [...COMMON, RouterLink, StatusTag, FormsModule, NzInputModule, EmptyState, ConsultationTypeTag],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head"><div><h1 class="m-page-title">Appointments</h1><p class="m-page-sub">Your assigned appointments.</p></div>
      <div class="m-actions"><input nz-input type="date" [(ngModel)]="date" (ngModelChange)="load()" aria-label="Date" />
        <button nz-button class="m-btn-secondary" (click)="date = ''; load()">Upcoming</button></div></div>
    @if (items().length) {
      <div class="m-card m-table-wrap"><nz-table [nzData]="items()" [nzPageSize]="20" nzSize="middle">
        <thead><tr><th>Date &amp; time</th><th>Patient</th><th>Type</th><th>Reason</th><th>Status</th><th></th></tr></thead>
        <tbody>@for (a of items(); track a.id) {
          <tr><td>{{ a.startAt | clinic: 'EEE d MMM · hh:mm a' }}</td><td>{{ a.patient.name }}</td><td><div class="type">${TYPE_CELL}</div></td><td>{{ a.reason || '—' }}</td>
            <td><m-status [value]="a.status" /></td><td><a nz-button nzSize="small" [routerLink]="['/doctor/consultation', a.id]">Open</a></td></tr>
        }</tbody></nz-table></div>
    } @else { <m-empty text="No appointments for this selection." /> }`,
  styles: `:host { display: contents; } .type { display: flex; gap: 6px; flex-wrap: wrap; align-items: center; }`,
})
export class DoctorAppointments implements OnInit {
  private readonly http = inject(HttpClient);
  protected date = '';
  protected readonly items = signal<Appointment[]>([]);
  ngOnInit(): void { void this.load(); }
  protected async load(): Promise<void> {
    const params: Record<string, string> = this.date ? { date: this.date } : { scope: 'upcoming' };
    this.items.set(await firstValueFrom(this.http.get<Appointment[]>('/api/appointments', { params })));
  }
}

// ---------------------------------------------------------------- Consultation (medical record + complete)
@Component({
  selector: 'm-consultation',
  imports: [...COMMON, StatusTag, ReactiveFormsModule, NzInputModule, NzPopconfirmModule, LkrPipe, ConsultationTypeTag, JoinOnline, MeetingLinkManager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (a(); as a) {
      <div class="m-head"><div><h1 class="m-page-title">Consultation</h1>
        <p class="m-page-sub">{{ a.patient.name }} · {{ a.startAt | clinic }} · {{ a.reference }}</p></div>
        <div class="m-actions"><m-consultation-type [type]="a.consultationType" /><m-status [value]="a.status" /></div></div>

      @if (a.consultationType === 'Online') {
        <section class="m-card pad online" aria-labelledby="online-title">
          <h2 class="m-section-title" id="online-title">Online consultation</h2>
          <p class="m-muted">Hosted in your own Zoom account; Medora only stores the participant invitation link (encrypted) and does not
            host or record the video. No check-in is needed for online consultations.</p>
          <div class="online-grid">
            <m-meeting-link [appointment]="a" (changed)="linkChanged($event)" />
            <m-join-online [appointment]="a" />
          </div>
        </section>
      }

      <div class="layout">
        <section class="m-card pad main">
          <h2 class="m-section-title">Consultation notes <span class="m-muted conf">Confidential — visible to you and the patient only</span></h2>
          @if (a.reason) { <p class="m-muted">Reason for visit: {{ a.reason }}</p> }
          <form [formGroup]="form" (ngSubmit)="save()" class="form" novalidate>
            <label>Presenting complaint<textarea nz-input formControlName="complaint" maxlength="2000"></textarea></label>
            <label>Diagnosis<textarea nz-input formControlName="diagnosis" maxlength="2000"></textarea></label>
            <label>Treatment<textarea nz-input formControlName="treatment" maxlength="2000"></textarea></label>
            <label>Prescription<textarea nz-input formControlName="prescription" maxlength="2000"></textarea></label>
            <label>Private notes<textarea nz-input formControlName="notes" maxlength="4000"></textarea></label>
            <label class="short">Follow-up date<input nz-input type="date" formControlName="followUpDate" /></label>
            @if (editable()) {
              <div class="m-actions">
                <button nz-button class="m-btn-secondary" [nzLoading]="saving()">Save notes</button>
                <button type="button" nz-button nzType="primary" [disabled]="!hasRecord()" nz-popconfirm
                        nzPopconfirmTitle="Mark this consultation as completed?" (nzOnConfirm)="complete()">Complete appointment</button>
                @if (a.status === 'Confirmed') { <button type="button" nz-button class="m-btn-danger" nz-popconfirm nzPopconfirmTitle="Mark as no-show?" (nzOnConfirm)="noShow()">No-show</button> }
              </div>
              @if (!hasRecord()) { <p class="m-muted">Save the notes before completing the appointment.</p> }
            }
          </form>
        </section>

        <aside class="m-card pad side">
          <h2 class="h">Patient</h2>
          <dl class="dl"><dt class="m-muted">Name</dt><dd>{{ a.patient.name }}</dd><dt class="m-muted">Phone</dt><dd>{{ a.patient.phone || '—' }}</dd>
            <dt class="m-muted">Payment</dt><dd><m-status [value]="a.paymentStatus" /></dd><dt class="m-muted">Fee</dt><dd>{{ a.doctor.fee | lkr }}</dd></dl>
          <h2 class="h">Previous visits</h2>
          @for (h of history(); track h.id) {
            @if (h.appointmentId !== a.id) {
              <div class="hist"><b>{{ h.appointmentAt | clinic: 'd MMM y' }}</b> · {{ h.doctorName }}<br />
                <span class="m-muted">{{ h.diagnosis || 'No diagnosis recorded' }}</span></div>
            }
          } @empty { <p class="m-muted">No previous records.</p> }
        </aside>
      </div>
    } @else if (error()) { <p class="m-error">{{ error() }}</p> }`,
  styles: `
    :host { display: contents; } .pad { padding: 24px; } .layout { display: flex; gap: 24px; flex-wrap: wrap; align-items: flex-start; }
    .main { flex: 2 1 460px; } .side { flex: 1 1 280px; } .conf { font-size: 12px; font-weight: 500; margin-left: 8px; }
    .form { display: flex; flex-direction: column; gap: 14px; } label { display: flex; flex-direction: column; gap: 6px; font-weight: 500; font-size: 14px; }
    .short { max-width: 220px; } .h { font-size: 16px; font-weight: 600; margin: 0 0 12px; }
    .dl { display: grid; grid-template-columns: auto 1fr; gap: 8px 12px; margin: 0 0 20px; } dd { margin: 0; font-weight: 600; }
    .hist { padding: 8px 0; border-top: 1px solid #E2E8F0; font-size: 14px; }
    .online p { margin: 0 0 16px; } .online-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); gap: 24px; align-items: start; }
  `,
})
export class Consultation implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly msg = inject(NzMessageService);
  readonly id = input.required<string>();
  protected readonly a = signal<Appointment | null>(null);
  protected readonly history = signal<MedicalRecord[]>([]);
  protected readonly hasRecord = signal(false);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly editable = computed(() => ['Confirmed', 'CheckedIn'].includes(this.a()?.status ?? ''));
  protected readonly form = inject(NonNullableFormBuilder).group({
    complaint: [''], diagnosis: [''], treatment: [''], prescription: [''], notes: [''], followUpDate: [''],
  });

  async ngOnInit(): Promise<void> {
    try {
      const a = await firstValueFrom(this.http.get<Appointment>(`/api/appointments/${this.id()}`));
      this.a.set(a); this.hasRecord.set(a.hasMedicalRecord);
      if (a.hasMedicalRecord) {
        const r = await firstValueFrom(this.http.get<MedicalRecord>(`/api/appointments/${a.id}/medical-record`));
        this.form.patchValue({ ...r, complaint: r.complaint ?? '', diagnosis: r.diagnosis ?? '', treatment: r.treatment ?? '', prescription: r.prescription ?? '', notes: r.notes ?? '', followUpDate: r.followUpDate ?? '' });
      }
      if (!this.editable()) this.form.disable();
      this.history.set(await firstValueFrom(this.http.get<MedicalRecord[]>(`/api/patients/${a.patient.id}/history`)));
    } catch (e) { this.error.set(problemMessage(e)); }
  }

  protected async save(): Promise<void> {
    this.saving.set(true);
    const v = this.form.getRawValue();
    try {
      await firstValueFrom(this.http.put(`/api/appointments/${this.id()}/medical-record`, { ...v, followUpDate: v.followUpDate || null }));
      this.hasRecord.set(true); this.msg.success('Consultation notes saved (encrypted).');
    } catch (e) { this.msg.error(problemMessage(e)); }
    finally { this.saving.set(false); }
  }

  /** Keeps the link status shown by the Join panel in step after an add or removal (the link itself is not kept here). */
  protected linkChanged(hasLink: boolean): void {
    this.a.update((a) => (a ? { ...a, hasMeetingLink: hasLink } : a));
  }

  protected async complete(): Promise<void> {
    try { this.a.set(await firstValueFrom(this.http.post<Appointment>(`/api/appointments/${this.id()}/complete`, {}))); this.form.disable(); this.msg.success('Appointment completed. The patient has been notified.'); }
    catch (e) { this.msg.error(problemMessage(e)); }
  }

  protected async noShow(): Promise<void> {
    try { this.a.set(await firstValueFrom(this.http.post<Appointment>(`/api/appointments/${this.id()}/no-show`, {}))); this.form.disable(); }
    catch (e) { this.msg.error(problemMessage(e)); }
  }
}

// ---------------------------------------------------------------- My patients (doctor)
@Component({
  selector: 'm-doctor-patients',
  imports: [...COMMON, FormsModule, NzInputModule, EmptyState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head"><div><h1 class="m-page-title">My Patients</h1><p class="m-page-sub">Patients who have appointments with you.</p></div>
      <input nz-input placeholder="Search patients" [(ngModel)]="q" (ngModelChange)="load()" style="max-width:280px" /></div>
    @if (items().length) {
      <div class="m-card m-table-wrap"><nz-table [nzData]="items()" [nzPageSize]="20" nzSize="middle">
        <thead><tr><th>Name</th><th>Phone</th><th>Date of birth</th><th></th></tr></thead>
        <tbody>@for (p of items(); track p.id) {
          <tr><td>{{ p.firstName }} {{ p.lastName }}</td><td>{{ p.phone || '—' }}</td><td>{{ p.dateOfBirth || '—' }}</td>
            <td><button nz-button nzSize="small" (click)="open(p)">Medical history</button></td></tr>
          @if (selected() === p.id) { <tr><td colspan="4">
            @for (h of history(); track h.id) { <div class="hist"><b>{{ h.appointmentAt | clinic: 'd MMM y' }}</b> · {{ h.doctorName }} — {{ h.diagnosis || 'No diagnosis' }}
              @if (h.treatment) { <span class="m-muted"> · {{ h.treatment }}</span> }</div> }
            @empty { <span class="m-muted">No records yet.</span> }</td></tr> }
        }</tbody></nz-table></div>
    } @else { <m-empty text="No patients yet." /> }`,
  styles: `:host { display: contents; } .hist { padding: 4px 0; font-size: 14px; }`,
})
export class DoctorPatients implements OnInit {
  private readonly http = inject(HttpClient);
  protected q = '';
  protected readonly items = signal<Patient[]>([]);
  protected readonly selected = signal<number | null>(null);
  protected readonly history = signal<MedicalRecord[]>([]);
  ngOnInit(): void { void this.load(); }
  protected async load(): Promise<void> { this.items.set(await firstValueFrom(this.http.get<Patient[]>('/api/patients', { params: this.q ? { q: this.q } : {} }))); }
  protected async open(p: Patient): Promise<void> {
    if (this.selected() === p.id) { this.selected.set(null); return; }
    this.history.set(await firstValueFrom(this.http.get<MedicalRecord[]>(`/api/patients/${p.id}/history`)));
    this.selected.set(p.id);
  }
}

// ---------------------------------------------------------------- Schedule & leave (doctor own; Admin any)
const DAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];

@Component({
  selector: 'm-schedule',
  imports: [...COMMON, RouterLink, FormsModule, NzInputModule, NzPopconfirmModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head"><div><h1 class="m-page-title">Schedule &amp; Leave</h1>
      <p class="m-page-sub">{{ doctor()?.name }} · Weekly sessions define the bookable slots (Asia/Colombo time).</p></div>
      @if (isAdmin) { <a nz-button class="m-btn-secondary" routerLink="/admin/doctors">Back to doctors</a> }</div>

    <section class="m-card pad">
      <h2 class="m-section-title">Weekly sessions</h2>
      <div class="m-table-wrap"><table class="sessions">
        <thead><tr><th>Day</th><th>Start</th><th>End</th><th>Slot length</th><th></th></tr></thead>
        <tbody>@for (s of sessions(); track $index; let i = $index) {
          <tr><td><select nz-input [(ngModel)]="s.dayOfWeek">@for (d of days; track $index) { <option [ngValue]="$index">{{ d }}</option> }</select></td>
            <td><input nz-input type="time" step="900" [(ngModel)]="s.startTime" /></td>
            <td><input nz-input type="time" step="900" [(ngModel)]="s.endTime" /></td>
            <td><select nz-input [(ngModel)]="s.slotMinutes">@for (m of [15, 30, 45, 60]; track m) { <option [ngValue]="m">{{ m }} min</option> }</select></td>
            <td><button nz-button class="m-btn-danger" nzSize="small" (click)="remove(i)">Remove</button></td></tr>
        }</tbody></table></div>
      <div class="m-actions top"><button nz-button class="m-btn-secondary" (click)="add()">+ Add session</button>
        <button nz-button nzType="primary" [nzLoading]="saving()" (click)="save()">Save schedule</button></div>
      <p class="m-muted">Changes apply from today. Existing appointments are kept. Overlapping sessions are rejected.</p>
    </section>

    <section class="m-card pad">
      <h2 class="m-section-title">Leave</h2>
      <div class="leave-form">
        <label>From<input nz-input type="datetime-local" step="900" [(ngModel)]="leaveFrom" /></label>
        <label>To<input nz-input type="datetime-local" step="900" [(ngModel)]="leaveTo" /></label>
        <label class="grow">Reason<input nz-input [(ngModel)]="leaveReason" maxlength="200" placeholder="e.g. Conference" /></label>
        <button nz-button nzType="primary" (click)="addLeave()">Add leave</button>
      </div>
      @for (l of leaves(); track l.id) {
        <div class="leave"><span><b>{{ l.startAt | clinic: 'd MMM y, hh:mm a' }}</b> → <b>{{ l.endAt | clinic: 'd MMM y, hh:mm a' }}</b>
          <span class="m-muted"> {{ l.reason }}</span></span>
          <button nz-button nzSize="small" class="m-btn-danger" nz-popconfirm nzPopconfirmTitle="Remove this leave?" (nzOnConfirm)="removeLeave(l)">Remove</button></div>
      } @empty { <p class="m-muted">No upcoming leave.</p> }
    </section>`,
  styles: `
    :host { display: contents; } .pad { padding: 24px; } .top { margin: 16px 0 8px; }
    .sessions { width: 100%; border-collapse: collapse; } .sessions th { text-align: left; font-size: 13px; color: #64748B; padding: 6px; }
    .sessions td { padding: 6px; } .leave-form { display: flex; gap: 12px; flex-wrap: wrap; align-items: flex-end; margin-bottom: 16px; }
    .leave-form label { display: flex; flex-direction: column; gap: 6px; font-size: 14px; font-weight: 500; } .grow { flex: 1; min-width: 200px; }
    .leave { display: flex; justify-content: space-between; gap: 12px; padding: 10px 0; border-top: 1px solid #E2E8F0; flex-wrap: wrap; }
  `,
})
export class Schedule implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly msg = inject(NzMessageService);
  private readonly auth = inject(AuthService);
  /** Route param for Admins (/admin/doctors/:doctorId/schedule). Doctors manage their own. */
  readonly doctorId = input<string | undefined>();
  protected readonly isAdmin = this.auth.role() === 'Admin';
  protected readonly days = DAYS;
  protected readonly doctor = signal<DoctorSummary | null>(null);
  protected readonly sessions = signal<Session[]>([]);
  protected readonly leaves = signal<Leave[]>([]);
  protected readonly saving = signal(false);
  protected leaveFrom = ''; protected leaveTo = ''; protected leaveReason = '';
  private id = 0;

  async ngOnInit(): Promise<void> {
    const d = this.doctorId()
      ? await firstValueFrom(this.http.get<DoctorSummary>(`/api/doctors/${this.doctorId()}`))
      : await firstValueFrom(this.http.get<DoctorSummary>('/api/doctors/me'));
    this.doctor.set(d); this.id = d.id;
    await this.load();
  }

  private async load(): Promise<void> {
    this.sessions.set(await firstValueFrom(this.http.get<Session[]>(`/api/doctors/${this.id}/sessions`)));
    this.leaves.set(await firstValueFrom(this.http.get<Leave[]>(`/api/doctors/${this.id}/leaves`)));
  }

  protected add(): void { this.sessions.update((s) => [...s, { dayOfWeek: 1, startTime: '09:00', endTime: '12:00', slotMinutes: 30 }]); }
  protected remove(i: number): void { this.sessions.update((s) => s.filter((_, j) => j !== i)); }

  protected async save(): Promise<void> {
    this.saving.set(true);
    try {
      this.sessions.set(await firstValueFrom(this.http.put<Session[]>(`/api/doctors/${this.id}/sessions`, this.sessions())));
      this.msg.success('Schedule saved.');
    } catch (e) { this.msg.error(problemMessage(e)); }
    finally { this.saving.set(false); }
  }

  protected async addLeave(): Promise<void> {
    if (!this.leaveFrom || !this.leaveTo) { this.msg.error('Choose the start and end of the leave.'); return; }
    try {
      this.leaves.set(await firstValueFrom(this.http.post<Leave[]>(`/api/doctors/${this.id}/leaves`, {
        startAt: this.leaveFrom + ':00+05:30', endAt: this.leaveTo + ':00+05:30', reason: this.leaveReason || null })));
      this.leaveFrom = this.leaveTo = this.leaveReason = '';
      this.msg.success('Leave added. Those times are no longer bookable.');
    } catch (e) { this.msg.error(problemMessage(e)); }
  }

  protected async removeLeave(l: Leave): Promise<void> {
    try { await firstValueFrom(this.http.delete(`/api/doctors/${this.id}/leaves/${l.id}`)); await this.load(); }
    catch (e) { this.msg.error(problemMessage(e)); }
  }
}

