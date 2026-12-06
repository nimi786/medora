import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzMessageService } from 'ng-zorro-antd/message';
import { NzPopconfirmModule } from 'ng-zorro-antd/popconfirm';
import { ClinicDatePipe, greeting, initials } from '../../core/format';
import { problemMessage } from '../../core/http';
import { Appointment, Specialization } from '../../core/models';
import { StatCard, StatusTag } from '../../shared/ui/bits';
import { ConsultationTypeTag, JoinOnline } from '../../shared/ui/consultation';
import { Icon, MedoraIconName } from '../../shared/ui/icon';

interface PatientDashboardData { firstName: string; upcoming: number; completed: number; unreadNotifications: number; nextAppointment: Appointment | null; }

/** Patient Dashboard from design-reference/Dashboard.dc.html — every value now comes from the database. */
@Component({
  selector: 'm-patient-dashboard',
  imports: [RouterLink, NzButtonModule, NzPopconfirmModule, ClinicDatePipe, StatCard, StatusTag, Icon, ConsultationTypeTag, JoinOnline],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head">
      <div><h1 class="m-page-title">{{ hello }}, {{ data()?.firstName }}</h1>
        <p class="m-page-sub">Manage your appointments and find the care you need.</p></div>
      <a nz-button nzType="primary" routerLink="/patient/doctors">+ Book Appointment</a>
    </div>

    <div class="m-grid">
      <m-stat icon="calendar" label="Upcoming Appointments" [value]="data()?.upcoming ?? '–'" />
      <m-stat icon="check" label="Completed Appointments" [value]="data()?.completed ?? '–'" />
      <m-stat icon="bell" label="Notifications" [value]="data()?.unreadNotifications ?? '–'" />
    </div>

    <section>
      <h2 class="m-section-title">Next Appointment</h2>
      @if (data()?.nextAppointment; as a) {
        <div class="m-card next">
          <div class="m-avatar big">{{ initials(a.doctor.name) }}</div>
          <div class="info">
            <div class="doc">{{ a.doctor.name }}</div>
            <div class="m-muted spec">{{ a.doctor.title }}</div>
            <div class="when">{{ a.startAt | clinic }}</div>
            <div class="tags"><m-status [value]="a.status" /><m-consultation-type [type]="a.consultationType" />
              <span class="m-muted">Appointment ID: {{ a.reference }}</span><m-status [value]="a.paymentStatus" /></div>
            @if (a.consultationType === 'Online') { <m-join-online class="online" [appointment]="a" /> }
          </div>
          <div class="m-actions">
            <a nz-button class="m-btn-secondary" routerLink="/patient/appointments" [queryParams]="{ id: a.id }">View Details</a>
            @if (a.canPatientChange) {
              <a nz-button class="m-btn-secondary" [routerLink]="['/patient/book', a.doctor.id]" [queryParams]="{ reschedule: a.id }">Reschedule</a>
              <button nz-button class="m-btn-danger" nz-popconfirm nzPopconfirmTitle="Cancel this appointment?" nzOkText="Yes, cancel"
                      nzCancelText="Keep it" (nzOnConfirm)="cancel(a)">Cancel</button>
            }
          </div>
        </div>
      } @else if (data()) {
        <div class="m-card next empty"><p class="m-muted">You have no upcoming appointments.</p>
          <a nz-button nzType="primary" routerLink="/patient/doctors">Find a doctor</a></div>
      }
    </section>

    <section>
      <h2 class="m-section-title">Quick Actions</h2>
      <div class="m-grid">
        <a class="m-card m-tile" routerLink="/patient/doctors"><span class="ic"><m-icon name="search" /></span><span class="lbl">Find Doctor</span><span class="chev">›</span></a>
        <a class="m-card m-tile" routerLink="/patient/doctors"><span class="ic"><m-icon name="calendar" /></span><span class="lbl">Book Appointment</span><span class="chev">›</span></a>
        <a class="m-card m-tile" routerLink="/patient/appointments"><span class="ic"><m-icon name="calendar" /></span><span class="lbl">My Appointments</span><span class="chev">›</span></a>
      </div>
    </section>

    <section>
      <h2 class="m-section-title">Popular Specializations</h2>
      <div class="specs">
        @for (s of specs(); track s.id) {
          <a class="m-card m-tile" routerLink="/patient/doctors" [queryParams]="{ specializationId: s.id }">
            <span class="ic"><m-icon [name]="icon(s.iconKey)" /></span><span class="lbl">{{ s.name }}</span><span class="chev">›</span></a>
        }
      </div>
    </section>
  `,
  styles: `
    :host { display: contents; }
    .next { padding: 24px; display: flex; align-items: center; gap: 20px; flex-wrap: wrap; }
    .next.empty { flex-direction: column; align-items: flex-start; gap: 12px; }
    .big { width: 64px; height: 64px; font-size: 20px; }
    .info { flex: 1; min-width: 220px; } .doc { font-size: 18px; font-weight: 600; } .spec { font-size: 14px; }
    .when { margin-top: 8px; font-size: 15px; } .tags { margin-top: 8px; display: flex; gap: 8px; align-items: center; flex-wrap: wrap; }
    .online { margin-top: 12px; }
    .specs { display: grid; grid-template-columns: repeat(auto-fit, minmax(200px, 1fr)); gap: 16px; }
  `,
})
export class PatientDashboard implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly msg = inject(NzMessageService);
  protected readonly router = inject(Router);
  protected readonly data = signal<PatientDashboardData | null>(null);
  protected readonly specs = signal<Specialization[]>([]);
  protected readonly hello = greeting();
  protected readonly initials = initials;

  ngOnInit(): void { void this.load(); }

  private async load(): Promise<void> {
    const [d, s] = await Promise.all([
      firstValueFrom(this.http.get<PatientDashboardData>('/api/dashboard/patient')),
      firstValueFrom(this.http.get<Specialization[]>('/api/specializations')),
    ]);
    this.data.set(d); this.specs.set(s);
  }

  protected icon(key: string): MedoraIconName {
    return (['heart', 'pulse', 'drop', 'child'] as const).find((k) => k === key) ?? 'heart';
  }

  protected async cancel(a: Appointment): Promise<void> {
    try {
      await firstValueFrom(this.http.post(`/api/appointments/${a.id}/cancel`, { reason: 'Cancelled by patient' }));
      this.msg.success('Appointment cancelled.');
      await this.load();
    } catch (e) { this.msg.error(problemMessage(e)); }
  }
}
