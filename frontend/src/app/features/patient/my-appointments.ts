import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzMessageService } from 'ng-zorro-antd/message';
import { NzModalModule } from 'ng-zorro-antd/modal';
import { NzPopconfirmModule } from 'ng-zorro-antd/popconfirm';
import { NzTabsModule } from 'ng-zorro-antd/tabs';
import { ClinicDatePipe, LkrPipe, initials } from '../../core/format';
import { problemMessage } from '../../core/http';
import { Appointment, MedicalRecord } from '../../core/models';
import { EmptyState, StatusTag } from '../../shared/ui/bits';
import { ConsultationTypeTag, JoinOnline } from '../../shared/ui/consultation';
import { PaymentDialog } from '../../shared/ui/payment-dialog';

/** Patient appointment history with pay / reschedule / cancel, online join and read-only consultation summary. */
@Component({
  selector: 'm-my-appointments',
  imports: [RouterLink, NzButtonModule, NzModalModule, NzPopconfirmModule, NzTabsModule, ClinicDatePipe, LkrPipe, StatusTag, EmptyState, PaymentDialog, ConsultationTypeTag, JoinOnline],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head"><div><h1 class="m-page-title">My Appointments</h1><p class="m-page-sub">Upcoming visits, history, payments and consultation notes.</p></div>
      <a nz-button nzType="primary" routerLink="/patient/doctors">+ Book Appointment</a></div>

    <nz-tabs [nzSelectedIndex]="tab()" (nzSelectedIndexChange)="switch($event)">
      <nz-tab nzTitle="Upcoming"></nz-tab><nz-tab nzTitle="History"></nz-tab>
    </nz-tabs>

    <div class="list">
      @for (a of items(); track a.id) {
        <article class="m-card item" [class.hl]="a.id === highlight()">
          <div class="m-avatar av">{{ initials(a.doctor.name) }}</div>
          <div class="info">
            <div class="doc">{{ a.doctor.name }} <span class="m-muted">· {{ a.doctor.title }}</span></div>
            <div class="when">{{ a.startAt | clinic }}</div>
            <div class="tags"><m-status [value]="a.status" /><m-consultation-type [type]="a.consultationType" /><span class="m-muted">ID: {{ a.reference }}</span>
              <span class="m-muted">{{ a.doctor.fee | lkr }}</span><m-status [value]="a.paymentStatus" /></div>
            @if (a.cancelReason) { <div class="m-muted small">Reason: {{ a.cancelReason }}</div> }
            @if (a.consultationType === 'Online') { <m-join-online class="online" [appointment]="a" /> }
          </div>
          <div class="m-actions">
            @if (a.paymentStatus === 'Pending' && (a.status === 'Confirmed' || a.status === 'CheckedIn' || a.status === 'Completed')) {
              <button nz-button nzType="primary" (click)="paying.set(a)">Pay (simulated)</button>
            }
            @if (a.hasMedicalRecord) { <button nz-button class="m-btn-secondary" (click)="openRecord(a)">Consultation summary</button> }
            @if (a.canPatientChange) {
              <a nz-button class="m-btn-secondary" [routerLink]="['/patient/book', a.doctor.id]" [queryParams]="{ reschedule: a.id }">Reschedule</a>
              <button nz-button class="m-btn-danger" nz-popconfirm nzPopconfirmTitle="Cancel this appointment? Any payment is refunded (simulated)."
                      nzOkText="Yes, cancel" nzCancelText="Keep it" (nzOnConfirm)="cancel(a)">Cancel</button>
            } @else if (a.status === 'Confirmed') {
              <span class="m-muted small">Changes within 2 hours: please call the clinic.</span>
            }
          </div>
        </article>
      } @empty {
        @if (!loading()) { <m-empty [text]="tab() === 0 ? 'You have no upcoming appointments.' : 'No past appointments yet.'" /> }
      }
    </div>

    <m-payment-dialog [appointment]="paying()" (closed)="paid($event)" />

    <nz-modal [nzVisible]="!!record()" nzTitle="Consultation summary" [nzFooter]="null" (nzOnCancel)="record.set(null)">
      <ng-container *nzModalContent>
        @if (record(); as r) {
          <p class="m-muted">{{ r.doctorName }} · {{ r.appointmentAt | clinic }}</p>
          <dl class="rec">
            @if (r.complaint) { <dt>Complaint</dt><dd>{{ r.complaint }}</dd> }
            @if (r.diagnosis) { <dt>Diagnosis</dt><dd>{{ r.diagnosis }}</dd> }
            @if (r.treatment) { <dt>Treatment</dt><dd>{{ r.treatment }}</dd> }
            @if (r.prescription) { <dt>Prescription</dt><dd>{{ r.prescription }}</dd> }
            @if (r.followUpDate) { <dt>Follow-up</dt><dd>{{ r.followUpDate }}</dd> }
          </dl>
        }
      </ng-container>
    </nz-modal>
  `,
  styles: `
    :host { display: contents; }
    .list { display: flex; flex-direction: column; gap: 16px; }
    .item { padding: 20px; display: flex; gap: 16px; align-items: center; flex-wrap: wrap; } .item.hl { border-color: #2563EB; }
    .av { width: 48px; height: 48px; font-size: 16px; } .info { flex: 1; min-width: 240px; }
    .doc { font-weight: 600; font-size: 16px; } .when { margin-top: 4px; } .small { font-size: 13px; }
    .tags { margin-top: 8px; display: flex; gap: 8px; flex-wrap: wrap; align-items: center; } .online { margin-top: 12px; }
    .rec dt { font-weight: 600; margin-top: 8px; } .rec dd { margin: 2px 0 0; white-space: pre-wrap; }
  `,
})
export class MyAppointments implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly msg = inject(NzMessageService);
  readonly id = input<string | undefined>();
  protected readonly items = signal<Appointment[]>([]);
  protected readonly tab = signal(0);
  protected readonly loading = signal(true);
  protected readonly paying = signal<Appointment | null>(null);
  protected readonly record = signal<MedicalRecord | null>(null);
  protected readonly highlight = signal<number | null>(null);
  protected readonly initials = initials;

  ngOnInit(): void { if (this.id()) this.highlight.set(Number(this.id())); void this.load(); }

  protected switch(i: number): void { this.tab.set(i); void this.load(); }

  private async load(): Promise<void> {
    this.loading.set(true);
    try { this.items.set(await firstValueFrom(this.http.get<Appointment[]>('/api/appointments', { params: { scope: this.tab() === 0 ? 'upcoming' : 'past' } }))); }
    finally { this.loading.set(false); }
  }

  protected async cancel(a: Appointment): Promise<void> {
    try { await firstValueFrom(this.http.post(`/api/appointments/${a.id}/cancel`, { reason: 'Cancelled by patient' })); this.msg.success('Appointment cancelled.'); await this.load(); }
    catch (e) { this.msg.error(problemMessage(e)); }
  }

  protected async openRecord(a: Appointment): Promise<void> {
    try { this.record.set(await firstValueFrom(this.http.get<MedicalRecord>(`/api/appointments/${a.id}/medical-record`))); }
    catch (e) { this.msg.error(problemMessage(e)); }
  }

  protected async paid(ok: boolean): Promise<void> {
    this.paying.set(null);
    if (ok) { this.msg.success('Payment received (simulated).'); await this.load(); }
  }
}
