import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzTableModule } from 'ng-zorro-antd/table';
import { AuthService } from '../../core/auth.service';
import { ClinicDatePipe, LkrPipe, STATUS_LABEL, addDays, todayIso } from '../../core/format';
import { StatCard } from '../../shared/ui/bits';

interface Summary {
  total: number;
  byStatus: { status: string; count: number }[];
  byDoctor: { doctorId: number; doctor: string; specialization: string; total: number; completed: number; cancelled: number; noShow: number; revenue: number }[];
  patientActivity: { patientId: number; patient: string; visits: number; booked: number; cancelled: number; noShow: number; lastAppointment: string }[];
  payments: { currency: string; collected: number; refunded: number; failedAttempts: number; unpaidAppointments: number; byMethod: { method: string; count: number; amount: number }[] } | null;
  byChannel: { channel: string; count: number }[];
  /** Online consultation counts (D17). */
  byConsultationType: { type: 'InPerson' | 'Online'; count: number; completed: number }[];
  schedules: { doctorId: number; doctor: string; day: string; start: string; end: string; slotMinutes: number }[];
}

/** Database-driven operational reports. Doctors see only their own data; payment figures are Admin-only. */
@Component({
  selector: 'm-reports',
  imports: [FormsModule, NzButtonModule, NzInputModule, NzTableModule, ClinicDatePipe, LkrPipe, StatCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head"><div><h1 class="m-page-title">Reports</h1>
      <p class="m-page-sub">{{ isAdmin ? 'Clinic-wide figures' : 'Your appointments only' }} · generated live from the database.</p></div>
      <div class="m-actions">
        <label class="f">From<input nz-input type="date" [(ngModel)]="from" (ngModelChange)="load()" /></label>
        <label class="f">To<input nz-input type="date" [(ngModel)]="to" (ngModelChange)="load()" /></label>
        <a nz-button class="m-btn-secondary dl" [href]="'/api/reports/appointments.csv?from=' + from + '&to=' + to">Download CSV</a>
      </div></div>

    @if (s(); as s) {
      <div class="m-grid">
        <m-stat icon="calendar" label="Appointments" [value]="s.total" />
        @for (x of s.byStatus; track x.status) { @if (x.status === 'Completed' || x.status === 'Cancelled') { <m-stat [icon]="x.status === 'Completed' ? 'check' : 'activity'" [label]="label(x.status)" [value]="x.count" /> } }
        @for (x of s.byConsultationType; track x.type) { @if (x.type === 'Online') { <m-stat icon="video" label="Online Consultations" [value]="x.count" /> } }
        @if (s.payments; as p) { <m-stat icon="pulse" label="Collected" [value]="p.collected | lkr" /> }
      </div>

      <section><h2 class="m-section-title">Appointment status</h2>
        <div class="m-card bars">@for (x of s.byStatus; track x.status) {
          <div class="bar-row"><span class="bl">{{ label(x.status) }}</span>
            <span class="bar"><span class="fill" [style.width.%]="s.total ? (x.count / s.total) * 100 : 0"></span></span><b>{{ x.count }}</b></div>
        }</div></section>

      <section><h2 class="m-section-title">Consultation type</h2>
        <div class="m-card bars" data-test="by-type">@for (x of s.byConsultationType; track x.type) {
          <div class="bar-row"><span class="bl">{{ x.type === 'Online' ? 'Online' : 'In-person' }}</span>
            <span class="bar"><span class="fill" [style.width.%]="s.total ? (x.count / s.total) * 100 : 0"></span></span><b>{{ x.count }}</b></div>
          <div class="m-muted sub">{{ x.completed }} completed</div>
        }</div></section>

      <section><h2 class="m-section-title">Doctors</h2>
        <div class="m-card m-table-wrap"><nz-table [nzData]="s.byDoctor" [nzShowPagination]="false" nzSize="small">
          <thead><tr><th>Doctor</th><th>Specialization</th><th>Total</th><th>Completed</th><th>Cancelled</th><th>No-show</th>@if (isAdmin) { <th>Revenue</th> }</tr></thead>
          <tbody>@for (d of s.byDoctor; track d.doctorId) { <tr><td>{{ d.doctor }}</td><td>{{ d.specialization }}</td><td>{{ d.total }}</td><td>{{ d.completed }}</td><td>{{ d.cancelled }}</td><td>{{ d.noShow }}</td>@if (isAdmin) { <td>{{ d.revenue | lkr }}</td> }</tr> }</tbody>
        </nz-table></div></section>

      @if (s.payments; as p) {
        <section><h2 class="m-section-title">Payments (LKR)</h2>
          <div class="m-card pad"><dl class="dl">
            <dt class="m-muted">Collected</dt><dd>{{ p.collected | lkr }}</dd><dt class="m-muted">Refunded (simulated)</dt><dd>{{ p.refunded | lkr }}</dd>
            <dt class="m-muted">Failed attempts</dt><dd>{{ p.failedAttempts }}</dd><dt class="m-muted">Unpaid appointments</dt><dd>{{ p.unpaidAppointments }}</dd>
            @for (m of p.byMethod; track m.method) { <dt class="m-muted">{{ m.method === 'Cash' ? 'Cash at reception' : 'Simulated online' }}</dt><dd>{{ m.count }} · {{ m.amount | lkr }}</dd> }
          </dl></div></section>
      }

      <section><h2 class="m-section-title">Patient activity</h2>
        <div class="m-card m-table-wrap"><nz-table [nzData]="s.patientActivity" [nzPageSize]="10" nzSize="small">
          <thead><tr><th>Patient</th><th>Booked</th><th>Visits</th><th>Cancelled</th><th>No-show</th><th>Last appointment</th></tr></thead>
          <tbody>@for (p of s.patientActivity; track p.patientId) { <tr><td>{{ p.patient }}</td><td>{{ p.booked }}</td><td>{{ p.visits }}</td><td>{{ p.cancelled }}</td><td>{{ p.noShow }}</td><td>{{ p.lastAppointment | clinic: 'd MMM y' }}</td></tr> }</tbody>
        </nz-table></div></section>

      <section><h2 class="m-section-title">Doctor schedules</h2>
        <div class="m-card m-table-wrap"><nz-table [nzData]="s.schedules" [nzPageSize]="12" nzSize="small">
          <thead><tr><th>Doctor</th><th>Day</th><th>Session</th><th>Slot</th></tr></thead>
          <tbody>@for (x of s.schedules; track $index) { <tr><td>{{ x.doctor }}</td><td>{{ x.day }}</td><td>{{ x.start }} – {{ x.end }}</td><td>{{ x.slotMinutes }} min</td></tr> }</tbody>
        </nz-table></div></section>
    }`,
  styles: `
    :host { display: contents; } .pad { padding: 20px; } .f { display: flex; flex-direction: column; gap: 4px; font-size: 13px; font-weight: 500; }
    .dl { align-self: flex-end; } .bars { padding: 20px; display: flex; flex-direction: column; gap: 10px; }
    .bar-row { display: grid; grid-template-columns: 110px 1fr 40px; gap: 12px; align-items: center; font-size: 14px; }
    .sub { margin: -6px 0 0 122px; font-size: 12px; }
    .bar { height: 10px; background: #F1F5F9; border-radius: 5px; overflow: hidden; } .fill { display: block; height: 100%; background: #2563EB; }
    .dl { display: grid; grid-template-columns: auto 1fr; gap: 8px 24px; margin: 0; } dd { margin: 0; font-weight: 600; }
  `,
})
export class Reports implements OnInit {
  private readonly http = inject(HttpClient);
  protected readonly isAdmin = inject(AuthService).role() === 'Admin';
  protected from = addDays(todayIso(), -30);
  protected to = addDays(todayIso(), 30);
  protected readonly s = signal<Summary | null>(null);
  protected readonly label = (s: string) => STATUS_LABEL[s] ?? s;
  ngOnInit(): void { void this.load(); }
  protected async load(): Promise<void> {
    if (!this.from || !this.to) return;
    this.s.set(await firstValueFrom(this.http.get<Summary>('/api/reports/summary', { params: { from: this.from, to: this.to } })));
  }
}
