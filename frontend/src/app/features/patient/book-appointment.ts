import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzSelectModule } from 'ng-zorro-antd/select';
import { AuthService } from '../../core/auth.service';
import { ClinicFeaturesService } from '../../core/clinic-features';
import { ClinicDatePipe, LkrPipe, addDays, clinicDate, todayIso } from '../../core/format';
import { problemMessage } from '../../core/http';
import { Appointment, ConsultationType, DoctorSummary, Patient, Slot } from '../../core/models';
import { StatusTag } from '../../shared/ui/bits';
import { ConsultationTypeTag } from '../../shared/ui/consultation';
import { Icon, MedoraIconName } from '../../shared/ui/icon';
import { PaymentDialog } from '../../shared/ui/payment-dialog';

/**
 * Book Appointment from design-reference/Book.dc.html (duplicated dashboard block removed).
 * One component serves three flows: patient booking, Admin booking for a patient, and rescheduling.
 * New bookings choose the consultation type: in-person (default) or online video through an external Zoom link (D17).
 */
@Component({
  selector: 'm-book-appointment',
  imports: [FormsModule, RouterLink, NzButtonModule, NzInputModule, NzSelectModule, ClinicDatePipe, LkrPipe, StatusTag, PaymentDialog, ConsultationTypeTag, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './book-appointment.html',
  styleUrl: './book-appointment.scss',
})
export class BookAppointment implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  protected readonly auth = inject(AuthService);

  readonly doctorId = input.required<string>();
  readonly reschedule = input<string | undefined>();
  readonly date = input<string | undefined>();
  readonly patientId = input<string | undefined>();
  /** ?type=online preselects an online consultation (e.g. from the landing page). In-person stays the default. */
  readonly type = input<string | undefined>();

  protected readonly isAdmin = this.auth.role() === 'Admin';
  protected readonly doctor = signal<DoctorSummary | null>(null);
  protected readonly original = signal<Appointment | null>(null);
  protected readonly selectedDate = signal(todayIso());
  protected readonly slots = signal<Slot[]>([]);
  protected readonly selected = signal<Slot | null>(null);
  protected readonly loadingSlots = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly booked = signal<Appointment | null>(null);
  protected readonly paying = signal<Appointment | null>(null);
  protected reason = '';
  protected readonly consultationType = signal<ConsultationType>('InPerson');
  /** Set when the server refused an online booking because online consultations are switched off. */
  protected readonly onlineUnavailable = signal(false);
  private readonly features = inject(ClinicFeaturesService);
  /** The server reported (GET /api/clinic/features) that new online bookings are switched off. */
  protected readonly onlineOff = computed(() => this.features.online() === false);
  /** An online booking that the server is known to refuse: Confirm is disabled and the reason is shown. */
  protected readonly onlineBlocked = computed(() =>
    !this.isReschedule() && this.consultationType() === 'Online' && (this.onlineOff() || this.onlineUnavailable()));
  protected readonly types: { value: ConsultationType; label: string; icon: MedoraIconName; text: string }[] = [
    { value: 'InPerson', label: 'In-Person Visit', icon: 'user', text: 'Visit the doctor at the clinic.' },
    { value: 'Online', label: 'Online Video Consultation', icon: 'video', text: 'Meet the doctor by video through a Zoom link from the doctor.' },
  ];
  // Admin: patient picker
  protected readonly patients = signal<Patient[]>([]);
  protected patient: number | null = null;

  protected readonly today = todayIso();
  protected readonly days = computed(() => {
    const start = this.today;
    return Array.from({ length: 7 }, (_, i) => addDays(start, i));
  });
  protected readonly morning = computed(() => this.slots().filter((s) => Number(clinicDate(s.startAt, 'H')) < 12));
  protected readonly afternoon = computed(() => this.slots().filter((s) => Number(clinicDate(s.startAt, 'H')) >= 12));
  protected readonly step = computed(() => (this.booked() ? 4 : this.selected() ? 3 : this.selectedDate() ? 2 : 1));
  protected readonly isReschedule = computed(() => !!this.original());
  /** Rescheduling keeps the original type (the reschedule API only moves the time). */
  protected readonly shownType = computed<ConsultationType>(() => this.original()?.consultationType ?? this.consultationType());

  async ngOnInit(): Promise<void> {
    if (!this.reschedule()) void this.features.load();
    if (this.date()) this.selectedDate.set(this.date()!);
    if (this.type()?.toLowerCase() === 'online') this.consultationType.set('Online');
    try {
      this.doctor.set(await firstValueFrom(this.http.get<DoctorSummary>(`/api/doctors/${this.doctorId()}`)));
      if (this.reschedule()) {
        const a = await firstValueFrom(this.http.get<Appointment>(`/api/appointments/${this.reschedule()}`));
        this.original.set(a);
        this.selectedDate.set(a.startAt.slice(0, 10));
      } else if (!this.date() && this.doctor()?.nextAvailable) {
        this.selectedDate.set(this.doctor()!.nextAvailable!.slice(0, 10));
      }
      if (this.isAdmin) {
        await this.searchPatients('');
        if (this.patientId()) this.patient = Number(this.patientId());
      }
    } catch (e) { this.error.set(problemMessage(e)); }
    await this.loadSlots();
  }

  protected dayLabel(iso: string, fmt: string): string { return clinicDate(iso + 'T00:00:00+05:30', fmt); }

  protected async pickDate(iso: string): Promise<void> {
    if (!iso || iso < this.today) return;
    this.selectedDate.set(iso); this.selected.set(null);
    await this.loadSlots();
  }

  private async loadSlots(): Promise<void> {
    this.loadingSlots.set(true); this.error.set(null);
    try { this.slots.set(await firstValueFrom(this.http.get<Slot[]>(`/api/doctors/${this.doctorId()}/slots`, { params: { date: this.selectedDate() } }))); }
    catch (e) { this.error.set(problemMessage(e)); this.slots.set([]); }
    finally { this.loadingSlots.set(false); }
  }

  protected chooseType(t: ConsultationType): void {
    this.consultationType.set(t); this.onlineUnavailable.set(false); this.error.set(null);
  }

  protected async searchPatients(q: string): Promise<void> {
    this.patients.set(await firstValueFrom(this.http.get<Patient[]>('/api/patients', { params: q ? { q } : {} })));
  }

  protected async confirm(): Promise<void> {
    const slot = this.selected();
    if (!slot) { this.error.set('Please select a time slot.'); return; }
    if (this.isAdmin && !this.isReschedule() && !this.patient) { this.error.set('Please select the patient.'); return; }
    this.busy.set(true); this.error.set(null);
    try {
      const a = this.isReschedule()
        ? await firstValueFrom(this.http.post<Appointment>(`/api/appointments/${this.original()!.id}/reschedule`, { startAt: slot.startAt }))
        : await firstValueFrom(this.http.post<Appointment>('/api/appointments', {
            doctorId: Number(this.doctorId()), startAt: slot.startAt, reason: this.reason.trim() || null,
            patientId: this.isAdmin ? this.patient : null, consultationType: this.consultationType(),
          }));
      this.booked.set(a);
    } catch (e) {
      this.error.set(problemMessage(e));
      if (e instanceof HttpErrorResponse && e.status === 409 && e.error?.code === 'online_unavailable') {
        // Never fall back to an in-person booking silently: keep the choice and the slot, and explain.
        this.onlineUnavailable.set(true);
        return;
      }
      await this.loadSlots(); // someone may have just taken the slot — refresh availability
      this.selected.set(null);
    } finally { this.busy.set(false); }
  }

  protected cancel(): void { void this.router.navigateByUrl(this.isAdmin ? '/admin/appointments' : '/patient/doctors'); }

  protected paid(ok: boolean): void {
    const a = this.paying(); this.paying.set(null);
    if (ok && a) this.booked.set({ ...a, paymentStatus: 'Paid' });
  }
}
