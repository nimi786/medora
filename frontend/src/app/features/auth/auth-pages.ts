import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { AbstractControl, NonNullableFormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { ClinicDatePipe } from '../../core/format';
import { problemMessage } from '../../core/http';
import { AuthLayout } from '../../shared/ui/auth-layout';

const IMPORTS = [ReactiveFormsModule, RouterLink, NzFormModule, NzInputModule, NzButtonModule, NzAlertModule, AuthLayout];

/** Same rules as the server's Identity password policy (the server re-validates everything). */
export function strongPassword(c: AbstractControl): ValidationErrors | null {
  const v = String(c.value ?? '');
  return v.length >= 8 && /[a-z]/.test(v) && /[A-Z]/.test(v) && /\d/.test(v) ? null : { weak: true };
}
const PASSWORD_HINT = 'At least 8 characters with an uppercase letter, a lowercase letter and a number.';

function touchAll(form: { markAllAsTouched(): void; controls: Record<string, AbstractControl> }): void {
  form.markAllAsTouched();
  Object.values(form.controls).forEach((c) => { c.markAsDirty(); c.updateValueAndValidity({ onlySelf: true }); });
}

// ---------------------------------------------------------------- Register
@Component({
  selector: 'm-register',
  imports: IMPORTS,
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './login/login.scss',
  template: `
    <m-auth-layout>
      @if (done()) {
        <h2 class="title">Check your email</h2>
        <p class="m-muted sub">We sent a verification link to <b>{{ form.value.email }}</b>. Open it to activate your account, then sign in.</p>
        <nz-alert class="notice" nzType="info" nzShowIcon
          nzMessage="Email delivery is simulated in this demonstration. Open the development mailbox to see the message." />
        <div class="m-actions">
          <a nz-button nzType="primary" routerLink="/dev/mailbox" [queryParams]="{ to: form.value.email }">Open development mailbox</a>
          <a nz-button class="m-btn-secondary" routerLink="/verify-email" [queryParams]="{ email: form.value.email }">Resend email</a>
        </div>
        <p class="signup"><a routerLink="/login" [queryParams]="{ email: form.value.email }">Back to sign in</a></p>
      } @else {
        <h2 class="title">Create an Account</h2>
        <p class="m-muted sub">Register as a patient to book clinic appointments</p>
        @if (error(); as msg) { <nz-alert class="notice" nzType="error" [nzMessage]="msg" nzShowIcon /> }
        <form nz-form nzLayout="vertical" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <div class="two">
            <nz-form-item><label class="m-label" for="fn">First Name *</label>
              <nz-form-control nzErrorTip="First name is required."><input nz-input id="fn" formControlName="firstName" autocomplete="given-name" /></nz-form-control></nz-form-item>
            <nz-form-item><label class="m-label" for="ln">Last Name *</label>
              <nz-form-control nzErrorTip="Last name is required."><input nz-input id="ln" formControlName="lastName" autocomplete="family-name" /></nz-form-control></nz-form-item>
          </div>
          <nz-form-item><label class="m-label" for="em">Email Address *</label>
            <nz-form-control nzErrorTip="Enter a valid email address."><input nz-input id="em" type="email" formControlName="email" placeholder="example@email.com" autocomplete="email" /></nz-form-control></nz-form-item>
          <nz-form-item><label class="m-label" for="ph">Mobile Number</label>
            <nz-form-control nzErrorTip="Enter a valid phone number."><input nz-input id="ph" type="tel" formControlName="phone" placeholder="+94 77 123 4567" autocomplete="tel" /></nz-form-control></nz-form-item>
          <nz-form-item><label class="m-label" for="pw">Password *</label>
            <nz-form-control [nzErrorTip]="hint"><input nz-input id="pw" type="password" formControlName="password" autocomplete="new-password" /></nz-form-control>
            <div class="hint">{{ hint }}</div></nz-form-item>
          <nz-form-item><label class="m-label" for="pw2">Confirm Password *</label>
            <nz-form-control nzErrorTip="Passwords do not match."><input nz-input id="pw2" type="password" formControlName="confirm" autocomplete="new-password" /></nz-form-control></nz-form-item>
          <button nz-button nzType="primary" nzBlock type="submit" [nzLoading]="busy()">Create Account</button>
        </form>
        <p class="signup">Already have an account? <a routerLink="/login">Sign In</a></p>
      }
    </m-auth-layout>`,
})
export class Register {
  private readonly http = inject(HttpClient);
  private readonly fb = inject(NonNullableFormBuilder);
  protected readonly hint = PASSWORD_HINT;
  protected readonly form = this.fb.group({
    firstName: ['', [Validators.required, Validators.maxLength(100)]],
    lastName: ['', [Validators.required, Validators.maxLength(100)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(256)]],
    phone: ['', [Validators.pattern(/^[+\d][\d\s-]{6,19}$/)]],
    password: ['', [Validators.required, strongPassword]],
    confirm: ['', [Validators.required]],
  }, { validators: (g) => g.get('password')!.value === g.get('confirm')!.value ? null : (g.get('confirm')!.setErrors({ mismatch: true }), { mismatch: true }) });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly done = signal(false);

  protected async submit(): Promise<void> {
    if (this.form.invalid) { touchAll(this.form); return; }
    this.busy.set(true); this.error.set(null);
    const { confirm: _c, ...body } = this.form.getRawValue();
    try {
      // Note: no role is sent — the server always creates a Patient account.
      await firstValueFrom(this.http.post('/api/auth/register', { ...body, email: body.email.trim(), phone: body.phone || null }));
      this.done.set(true);
    } catch (e) { this.error.set(problemMessage(e)); }
    finally { this.busy.set(false); }
  }
}

// ---------------------------------------------------------------- Verify email (link target) + resend
@Component({
  selector: 'm-verify-email',
  imports: IMPORTS,
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './login/login.scss',
  template: `
    <m-auth-layout>
      <h2 class="title">Verify your email</h2>
      @if (verifying()) { <p class="m-muted sub">Verifying your email address…</p> }
      @if (success(); as msg) {
        <nz-alert class="notice" nzType="success" [nzMessage]="msg" nzShowIcon />
        <a nz-button nzType="primary" nzBlock routerLink="/login">Go to Sign In</a>
      } @else if (!verifying()) {
        @if (error(); as msg) { <nz-alert class="notice" nzType="error" [nzMessage]="msg" nzShowIcon /> }
        @if (sent()) { <nz-alert class="notice" nzType="info" nzShowIcon [nzMessage]="sentMsg" /> }
        <p class="m-muted sub">Enter your email address and we will send you a new verification link.</p>
        <form nz-form nzLayout="vertical" [formGroup]="form" (ngSubmit)="resend()" novalidate>
          <nz-form-item><label class="m-label" for="em">Email Address *</label>
            <nz-form-control nzErrorTip="Enter a valid email address."><input nz-input id="em" type="email" formControlName="email" autocomplete="email" /></nz-form-control></nz-form-item>
          <button nz-button nzType="primary" nzBlock type="submit" [nzLoading]="busy()">Send verification email</button>
        </form>
        <p class="signup"><a routerLink="/login">Back to sign in</a> · <a routerLink="/dev/mailbox" [queryParams]="{ to: form.value.email || null }">Development mailbox</a></p>
      }
    </m-auth-layout>`,
})
export class VerifyEmail implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  protected readonly form = inject(NonNullableFormBuilder).group({
    email: [this.route.snapshot.queryParamMap.get('email') ?? '', [Validators.required, Validators.email]],
  });
  protected readonly sentMsg = 'If an unverified account exists for this address, a new link has been sent (simulated email). Links can be requested once a minute.';
  protected readonly verifying = signal(false);
  protected readonly busy = signal(false);
  protected readonly sent = signal(false);
  protected readonly success = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);

  async ngOnInit(): Promise<void> {
    const q = this.route.snapshot.queryParamMap;
    const userId = q.get('userId'); const token = q.get('token');
    if (!userId || !token) return;
    this.verifying.set(true);
    try {
      const r = await firstValueFrom(this.http.post<{ message: string }>('/api/auth/confirm-email', { userId, token }));
      this.success.set(r.message);
    } catch (e) { this.error.set(problemMessage(e)); }
    finally { this.verifying.set(false); }
  }

  protected async resend(): Promise<void> {
    if (this.form.invalid) { touchAll(this.form); return; }
    this.busy.set(true); this.error.set(null); this.sent.set(false);
    try { await firstValueFrom(this.http.post('/api/auth/resend-verification', this.form.getRawValue())); this.sent.set(true); }
    catch (e) { this.error.set(problemMessage(e)); }
    finally { this.busy.set(false); }
  }
}

// ---------------------------------------------------------------- Forgot password
@Component({
  selector: 'm-forgot-password',
  imports: IMPORTS,
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './login/login.scss',
  template: `
    <m-auth-layout>
      <h2 class="title">Forgot Password</h2>
      <p class="m-muted sub">Enter your account email and we will send you a link to reset your password.</p>
      @if (sent()) {
        <nz-alert class="notice" nzType="info" nzShowIcon
          nzMessage="If an account exists for this email, a reset link has been sent. Email delivery is simulated — see the development mailbox." />
        <a nz-button nzType="primary" nzBlock routerLink="/dev/mailbox" [queryParams]="{ to: form.value.email }">Open development mailbox</a>
      } @else {
        @if (error(); as msg) { <nz-alert class="notice" nzType="error" [nzMessage]="msg" nzShowIcon /> }
        <form nz-form nzLayout="vertical" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <nz-form-item><label class="m-label" for="em">Email Address *</label>
            <nz-form-control nzErrorTip="Enter a valid email address."><input nz-input id="em" type="email" formControlName="email" placeholder="example@email.com" autocomplete="email" /></nz-form-control></nz-form-item>
          <button nz-button nzType="primary" nzBlock type="submit" [nzLoading]="busy()">Send reset link</button>
        </form>
      }
      <p class="signup"><a routerLink="/login">Back to sign in</a></p>
    </m-auth-layout>`,
})
export class ForgotPassword {
  private readonly http = inject(HttpClient);
  protected readonly form = inject(NonNullableFormBuilder).group({ email: ['', [Validators.required, Validators.email]] });
  protected readonly busy = signal(false);
  protected readonly sent = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async submit(): Promise<void> {
    if (this.form.invalid) { touchAll(this.form); return; }
    this.busy.set(true); this.error.set(null);
    try { await firstValueFrom(this.http.post('/api/auth/forgot-password', this.form.getRawValue())); this.sent.set(true); }
    catch (e) { this.error.set(problemMessage(e)); }
    finally { this.busy.set(false); }
  }
}

// ---------------------------------------------------------------- Reset password / accept invitation (shared form)
@Component({
  selector: 'm-set-password',
  imports: IMPORTS,
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './login/login.scss',
  template: `
    <m-auth-layout>
      <h2 class="title">{{ invitation ? 'Activate your doctor account' : 'Reset Password' }}</h2>
      <p class="m-muted sub">{{ invitation ? 'Welcome to Medora. Set and confirm your password once to activate your account. You will then sign in with it.' : 'Choose a new password for your account.' }}</p>
      @if (success(); as msg) {
        <nz-alert class="notice" nzType="success" [nzMessage]="msg" nzShowIcon />
        <a nz-button nzType="primary" nzBlock routerLink="/login" [queryParams]="{ email: email || null }">Go to Sign In</a>
      } @else if (!token) {
        <nz-alert class="notice" nzType="error" nzShowIcon nzMessage="This link is incomplete. Please use the full link from your email." />
      } @else {
        @if (error(); as msg) { <nz-alert class="notice" nzType="error" [nzMessage]="msg" nzShowIcon /> }
        <form nz-form nzLayout="vertical" [formGroup]="form" (ngSubmit)="submit()" novalidate>
          <nz-form-item><label class="m-label" for="pw">{{ invitation ? 'Password' : 'New Password' }} *</label>
            <nz-form-control [nzErrorTip]="hint"><input nz-input id="pw" type="password" formControlName="password" autocomplete="new-password" /></nz-form-control>
            <div class="hint">{{ hint }}</div></nz-form-item>
          <nz-form-item><label class="m-label" for="pw2">Confirm Password *</label>
            <nz-form-control nzErrorTip="Passwords do not match."><input nz-input id="pw2" type="password" formControlName="confirm" autocomplete="new-password" /></nz-form-control></nz-form-item>
          <button nz-button nzType="primary" nzBlock type="submit" [nzLoading]="busy()">{{ invitation ? 'Activate account' : 'Reset password' }}</button>
        </form>
      }
      <p class="signup"><a routerLink="/login">Back to sign in</a></p>
    </m-auth-layout>`,
})
export class SetPassword {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  protected readonly invitation = this.route.snapshot.data['mode'] === 'invitation';
  protected readonly token = this.route.snapshot.queryParamMap.get('token');
  protected readonly email = this.route.snapshot.queryParamMap.get('email');
  private readonly userId = this.route.snapshot.queryParamMap.get('userId');
  protected readonly hint = PASSWORD_HINT;
  protected readonly form = inject(NonNullableFormBuilder).group({
    password: ['', [Validators.required, strongPassword]],
    confirm: ['', [Validators.required]],
  }, { validators: (g) => g.get('password')!.value === g.get('confirm')!.value ? null : (g.get('confirm')!.setErrors({ mismatch: true }), { mismatch: true }) });
  protected readonly busy = signal(false);
  protected readonly success = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);

  protected async submit(): Promise<void> {
    if (this.form.invalid) { touchAll(this.form); return; }
    this.busy.set(true); this.error.set(null);
    const password = this.form.getRawValue().password;
    try {
      const r = this.invitation
        ? await firstValueFrom(this.http.post<{ message: string }>('/api/auth/accept-invitation', { userId: this.userId, token: this.token, password }))
        : await firstValueFrom(this.http.post<{ message: string }>('/api/auth/reset-password', { email: this.email, token: this.token, newPassword: password }));
      this.success.set(r.message);
    } catch (e) { this.error.set(problemMessage(e)); }
    finally { this.busy.set(false); }
  }
}

// ---------------------------------------------------------------- Development mailbox (DEVELOPMENT ONLY)
interface MailItem { id: string; sentAtUtc: string; to: string; subject: string; body: string; }

@Component({
  selector: 'm-dev-mailbox',
  imports: [RouterLink, NzButtonModule, NzAlertModule, ClinicDatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <main class="box">
      <div class="m-head">
        <div><h1 class="m-page-title">Development Mailbox</h1>
          <p class="m-page-sub">Simulated emails captured by the API. Available only in Development on this computer.</p></div>
        <div class="m-actions"><button nz-button class="m-btn-secondary" (click)="load()">Refresh</button><a nz-button routerLink="/login">Sign in</a></div>
      </div>
      <nz-alert nzType="warning" nzShowIcon nzMessage="SIMULATED EMAIL — these messages were not delivered to anyone. This page does not exist in production." />
      @if (error()) { <nz-alert nzType="error" nzShowIcon [nzMessage]="error()!" /> }
      @for (m of items(); track m.id) {
        <article class="m-card mail">
          <div class="meta"><b>{{ m.subject }}</b><span class="m-muted">To {{ m.to }} · {{ m.sentAtUtc | clinic: 'd MMM y, hh:mm:ss a' }}</span></div>
          <p class="body">
            @for (part of split(m.body); track $index) {
              @if (part.link) { <a class="m-link" [href]="part.text">{{ part.label }}</a> } @else { {{ part.text }} }
            }
          </p>
        </article>
      } @empty { <p class="m-muted">No messages yet{{ to ? ' for ' + to : '' }}.</p> }
    </main>`,
  styles: `
    .box { max-width: 900px; margin: 0 auto; padding: 32px 16px; display: flex; flex-direction: column; gap: 16px; }
    .mail { padding: 16px 20px; } .meta { display: flex; flex-direction: column; gap: 2px; margin-bottom: 8px; }
    .body { white-space: pre-wrap; font-size: 14px; margin: 0; word-break: break-word; }
  `,
})
export class DevMailbox implements OnInit {
  private readonly http = inject(HttpClient);
  protected readonly to = inject(ActivatedRoute).snapshot.queryParamMap.get('to');
  protected readonly items = signal<MailItem[]>([]);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void { void this.load(); }

  protected async load(): Promise<void> {
    try {
      const q = this.to ? `?to=${encodeURIComponent(this.to)}` : '';
      const r = await firstValueFrom(this.http.get<{ messages: MailItem[] }>(`/api/dev/mailbox${q}`));
      this.items.set(r.messages); this.error.set(null);
    } catch { this.error.set('The development mailbox is not available (it only exists when the API runs in Development).'); }
  }

  /** Renders links inside the email as clickable, same-origin links. */
  protected split(body: string): { text: string; link: boolean; label?: string }[] {
    return body.split(/(https?:\/\/\S+)/g).filter(Boolean).map((t) => {
      if (!/^https?:\/\//.test(t)) return { text: t, link: false };
      const u = new URL(t);
      const local = u.pathname + u.search; // keep the user on this origin
      const label = u.pathname.includes('verify') ? 'Verify my email address' : u.pathname.includes('reset') ? 'Reset my password' : u.pathname.includes('invitation') ? 'Accept invitation and set password' : 'Open link';
      return { text: local, link: true, label };
    });
  }
}
