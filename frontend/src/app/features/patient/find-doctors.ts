import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzModalModule } from 'ng-zorro-antd/modal';
import { ClinicDatePipe, LkrPipe, clinicDate, todayIso } from '../../core/format';
import { DoctorSummary, Specialization } from '../../core/models';
import { AuthService } from '../../core/auth.service';

/** Find Doctors from design-reference/FindDoctors.dc.html (duplicated dashboard block removed). */
@Component({
  selector: 'm-find-doctors',
  imports: [FormsModule, RouterLink, NzButtonModule, NzInputModule, NzModalModule, ClinicDatePipe, LkrPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div><h1 class="m-page-title">Find a Doctor</h1><p class="m-page-sub">Search doctors and choose an available appointment time.</p></div>

    <div class="m-card filters">
      <label class="m-label" for="s" style="margin:0">Search by doctor name or specialization</label>
      <input nz-input id="s" placeholder="Search by doctor name or specialization" [(ngModel)]="q" (ngModelChange)="search()" />
      <div class="row">
        <div class="f"><label class="m-label" for="sp">Specialization</label>
          <select nz-input id="sp" [(ngModel)]="specializationId" (ngModelChange)="search()">
            <option [ngValue]="null">All Specializations</option>
            @for (s of specs(); track s.id) { <option [ngValue]="s.id">{{ s.name }}</option> }
          </select></div>
        <div class="f"><label class="m-label" for="dt">Available Date</label>
          <input nz-input id="dt" type="date" [min]="today" [(ngModel)]="date" (ngModelChange)="search()" /></div>
        <button nz-button class="m-btn-secondary" (click)="clear()">Clear Filters</button>
      </div>
    </div>

    <div class="m-head"><h2 class="m-section-title" style="margin:0">Available Doctors</h2>
      <span class="m-muted">{{ loading() ? 'Searching…' : doctors().length + (doctors().length === 1 ? ' doctor' : ' doctors') + ' found' }}</span></div>

    <div class="cards">
      @for (d of doctors(); track d.id) {
        <div class="m-card doc">
          <div class="top"><div class="m-avatar av">{{ d.initials }}</div>
            <div><div class="name">{{ d.name }}</div><div class="m-muted">{{ d.title }}</div></div></div>
          <div class="m-muted q">{{ d.qualifications }} · {{ d.yearsExperience }} Years Experience</div>
          <div class="fee-row">
            @if (d.nextAvailable) { <span class="m-tag ok">{{ availabilityLabel(d) }}</span> } @else { <span class="m-tag neutral">No free slots soon</span> }
            <span class="fee">{{ d.consultationFee | lkr }}</span>
          </div>
          @if (d.nextAvailable) { <div class="m-muted">Next Available: {{ d.nextAvailable | clinic: 'EEE d MMM · hh:mm a' }}</div> }
          <div class="btns">
            <button nz-button class="m-btn-secondary" (click)="profile.set(d)">View Profile</button>
            <a nz-button nzType="primary" [routerLink]="[bookBase, d.id]" [queryParams]="bookParams()">Book Appointment</a>
          </div>
        </div>
      }
    </div>
    @if (!loading() && doctors().length === 0) { <p class="m-muted">No doctors match these filters. Try another date or specialization.</p> }

    <nz-modal [nzVisible]="!!profile()" [nzTitle]="profile()?.name" [nzFooter]="null" (nzOnCancel)="profile.set(null)">
      <ng-container *nzModalContent>
        @if (profile(); as d) {
          <p class="m-muted">{{ d.title }} · {{ d.specialization }}</p>
          <p>{{ d.bio || 'No biography provided.' }}</p>
          <dl class="dl"><dt class="m-muted">Qualifications</dt><dd>{{ d.qualifications }}</dd>
            <dt class="m-muted">Experience</dt><dd>{{ d.yearsExperience }} years</dd>
            <dt class="m-muted">Consultation fee</dt><dd>{{ d.consultationFee | lkr }}</dd>
            @if (d.room) { <dt class="m-muted">Room</dt><dd>{{ d.room }}</dd> }
            <dt class="m-muted">Next available</dt><dd>{{ d.nextAvailable ? (d.nextAvailable | clinic) : 'No free slots in the next 2 weeks' }}</dd></dl>
          <a nz-button nzType="primary" nzBlock [routerLink]="[bookBase, d.id]" [queryParams]="bookParams()" (click)="profile.set(null)">Book Appointment</a>
        }
      </ng-container>
    </nz-modal>
  `,
  styles: `
    :host { display: contents; }
    .filters { padding: 16px; display: flex; flex-direction: column; gap: 12px; }
    .row { display: flex; gap: 12px; flex-wrap: wrap; align-items: flex-end; } .f { flex: 1; min-width: 180px; }
    .cards { display: grid; grid-template-columns: repeat(auto-fill, minmax(280px, 1fr)); gap: 16px; }
    .doc { padding: 20px; display: flex; flex-direction: column; gap: 12px; min-height: 260px; }
    .top { display: flex; gap: 12px; align-items: center; } .av { width: 56px; height: 56px; font-size: 18px; }
    .name { font-weight: 600; font-size: 16px; } .q { font-size: 14px; }
    .fee-row { display: flex; justify-content: space-between; align-items: center; } .fee { font-weight: 600; }
    .btns { display: flex; gap: 8px; margin-top: auto; } .btns > * { flex: 1; }
    .dl { display: grid; grid-template-columns: auto 1fr; gap: 8px 16px; } dd { margin: 0; font-weight: 600; }
  `,
})
export class FindDoctors implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  protected readonly router = inject(Router);
  /** Bound from the query string (?specializationId=1). */
  readonly specializationIdParam = input<string | undefined>(undefined, { alias: 'specializationId' });
  /** ?type=online (from the landing page) is passed on to the booking page, where it preselects an online consultation. */
  readonly type = input<string | undefined>();

  protected readonly today = todayIso();
  protected readonly bookBase = this.auth.role() === 'Admin' ? '/admin/book' : '/patient/book';
  protected q = '';
  protected specializationId: number | null = null;
  protected date = '';
  protected readonly specs = signal<Specialization[]>([]);
  protected readonly doctors = signal<DoctorSummary[]>([]);
  protected readonly loading = signal(false);
  protected readonly profile = signal<DoctorSummary | null>(null);
  private timer?: ReturnType<typeof setTimeout>;

  protected bookParams(): Record<string, string> {
    const params: Record<string, string> = {};
    if (this.date) params['date'] = this.date;
    if (this.type()?.toLowerCase() === 'online') params['type'] = 'online';
    return params;
  }

  async ngOnInit(): Promise<void> {
    const p = this.specializationIdParam();
    if (p) this.specializationId = Number(p);
    this.specs.set(await firstValueFrom(this.http.get<Specialization[]>('/api/specializations')));
    await this.load();
  }

  protected search(): void { clearTimeout(this.timer); this.timer = setTimeout(() => void this.load(), 250); }
  protected clear(): void { this.q = ''; this.specializationId = null; this.date = ''; void this.load(); }

  protected availabilityLabel(d: DoctorSummary): string {
    if (this.date) return 'Available ' + clinicDate(this.date + 'T00:00:00+05:30', 'd MMM');
    return d.nextAvailable && d.nextAvailable.slice(0, 10) === this.today ? 'Available Today' : 'Available';
  }

  private async load(): Promise<void> {
    this.loading.set(true);
    const params: Record<string, string> = {};
    if (this.q.trim()) params['q'] = this.q.trim();
    if (this.specializationId) params['specializationId'] = String(this.specializationId);
    if (this.date) params['date'] = this.date;
    try { this.doctors.set(await firstValueFrom(this.http.get<DoctorSummary[]>('/api/doctors', { params }))); }
    finally { this.loading.set(false); }
  }
}
