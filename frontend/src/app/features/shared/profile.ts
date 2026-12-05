import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzMessageService } from 'ng-zorro-antd/message';
import { AuthService } from '../../core/auth.service';
import { problemMessage } from '../../core/http';
import { Patient } from '../../core/models';
import { strongPassword } from '../auth/auth-pages';

/** "My Profile": patient details (patients only) and change password (all roles). */
@Component({
  selector: 'm-profile',
  imports: [ReactiveFormsModule, NzButtonModule, NzFormModule, NzInputModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div><h1 class="m-page-title">My Profile</h1><p class="m-page-sub">{{ auth.user()?.email }}</p></div>

    @if (isPatient) {
      <section class="m-card pad">
        <h2 class="m-section-title">Personal details</h2>
        <form [formGroup]="form" (ngSubmit)="save()" class="grid" novalidate>
          <label>First name *<input nz-input formControlName="firstName" /></label>
          <label>Last name *<input nz-input formControlName="lastName" /></label>
          <label>Mobile<input nz-input type="tel" formControlName="phone" placeholder="+94 77 123 4567" /></label>
          <label>Date of birth<input nz-input type="date" formControlName="dateOfBirth" /></label>
          <label>Gender<select nz-input formControlName="gender"><option value="">Prefer not to say</option><option>Female</option><option>Male</option><option>Other</option></select></label>
          <label>NIC (optional)<input nz-input formControlName="nic" placeholder="199012345678" /></label>
          <label class="wide">Address<input nz-input formControlName="address" /></label>
          <label class="wide">Emergency contact<input nz-input formControlName="emergencyContact" placeholder="Name and phone" /></label>
          <div class="wide"><button nz-button nzType="primary" [nzLoading]="saving()">Save details</button>
            <span class="m-muted note">NIC is stored encrypted. Only you and the clinic Admin can see it.</span></div>
        </form>
      </section>
    }

    <section class="m-card pad">
      <h2 class="m-section-title">Change password</h2>
      <form [formGroup]="pw" (ngSubmit)="changePassword()" class="grid" novalidate>
        <label>Current password *<input nz-input type="password" formControlName="currentPassword" autocomplete="current-password" /></label>
        <label>New password *<input nz-input type="password" formControlName="newPassword" autocomplete="new-password" /></label>
        <div class="wide"><span class="m-muted">At least 8 characters with an uppercase letter, a lowercase letter and a number.</span></div>
        <div class="wide"><button nz-button nzType="primary" [nzLoading]="changing()">Change password</button></div>
      </form>
    </section>
  `,
  styles: `
    :host { display: contents; } .pad { padding: 24px; }
    .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(240px, 1fr)); gap: 16px; }
    label { display: flex; flex-direction: column; gap: 6px; font-size: 14px; font-weight: 500; }
    .wide { grid-column: 1 / -1; } .note { margin-left: 12px; }
  `,
})
export class Profile implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly msg = inject(NzMessageService);
  private readonly fb = inject(NonNullableFormBuilder);
  protected readonly auth = inject(AuthService);
  protected readonly isPatient = this.auth.role() === 'Patient';
  protected readonly saving = signal(false);
  protected readonly changing = signal(false);
  protected readonly form = this.fb.group({
    firstName: ['', Validators.required], lastName: ['', Validators.required], phone: [''], dateOfBirth: [''], gender: [''],
    nic: ['', Validators.pattern(/^(\d{9}[VvXx]|\d{12})$/)], address: [''], emergencyContact: [''],
  });
  protected readonly pw = this.fb.group({ currentPassword: ['', Validators.required], newPassword: ['', [Validators.required, strongPassword]] });

  async ngOnInit(): Promise<void> {
    if (!this.isPatient) return;
    const p = await firstValueFrom(this.http.get<Patient>('/api/patients/me'));
    this.form.patchValue({ ...p, phone: p.phone ?? '', dateOfBirth: p.dateOfBirth ?? '', gender: p.gender ?? '', nic: p.nic ?? '', address: p.address ?? '', emergencyContact: p.emergencyContact ?? '' });
  }

  protected async save(): Promise<void> {
    if (this.form.invalid) { this.msg.error('Please check the highlighted fields (NIC format: 12 digits or 9 digits + V/X).'); return; }
    this.saving.set(true);
    const v = this.form.getRawValue();
    try {
      await firstValueFrom(this.http.put('/api/patients/me', { ...v, phone: v.phone || null, dateOfBirth: v.dateOfBirth || null, gender: v.gender || null, nic: v.nic || null }));
      this.auth.user.update((u) => (u ? { ...u, firstName: v.firstName, lastName: v.lastName } : u));
      this.msg.success('Your details have been saved.');
    } catch (e) { this.msg.error(problemMessage(e)); }
    finally { this.saving.set(false); }
  }

  protected async changePassword(): Promise<void> {
    if (this.pw.invalid) { this.msg.error('The new password does not meet the password rules.'); return; }
    this.changing.set(true);
    try { await firstValueFrom(this.http.post('/api/auth/change-password', this.pw.getRawValue())); this.pw.reset(); this.msg.success('Password changed.'); }
    catch (e) { this.msg.error(problemMessage(e)); }
    finally { this.changing.set(false); }
  }
}
