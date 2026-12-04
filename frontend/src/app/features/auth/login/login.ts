import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { NzAlertModule } from 'ng-zorro-antd/alert';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzCheckboxModule } from 'ng-zorro-antd/checkbox';
import { NzFormModule } from 'ng-zorro-antd/form';
import { NzInputModule } from 'ng-zorro-antd/input';
import { AuthService } from '../../../core/auth.service';
import { problemMessage } from '../../../core/http';
import { AuthLayout } from '../../../shared/ui/auth-layout';

/** Login screen from design-reference/Main.dc.html, connected to the real authentication API. */
@Component({
  selector: 'm-login',
  imports: [ReactiveFormsModule, RouterLink, NzFormModule, NzInputModule, NzCheckboxModule, NzButtonModule, NzAlertModule, AuthLayout],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './login.html',
  styleUrl: './login.scss',
})
export class Login {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  // The original prototype pre-filled the password with "password"; the real form starts empty.
  protected readonly form = this.fb.group({
    email: [this.route.snapshot.queryParamMap.get('email') ?? '', [Validators.required, Validators.email, Validators.maxLength(256)]],
    password: ['', [Validators.required]],
    rememberMe: [false],
  });

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly needsVerification = signal(false);
  protected readonly info = signal<string | null>(
    this.route.snapshot.queryParamMap.has('expired') ? 'Your session has ended. Please sign in again.' : null);

  protected async submit(): Promise<void> {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      Object.values(this.form.controls).forEach((c) => c.updateValueAndValidity({ onlySelf: true }));
      return;
    }
    this.busy.set(true); this.error.set(null); this.info.set(null); this.needsVerification.set(false);
    const { email, password, rememberMe } = this.form.getRawValue();
    try {
      const me = await this.auth.login(email.trim(), password, rememberMe);
      const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl');
      await this.router.navigateByUrl(returnUrl?.startsWith('/') && !returnUrl.startsWith('//') ? returnUrl : this.auth.homeFor(me.role));
    } catch (e) {
      this.error.set(problemMessage(e, 'Sign-in failed.'));
      this.needsVerification.set(e instanceof HttpErrorResponse && e.error?.code === 'email_not_confirmed');
      this.form.controls.password.reset('');
    } finally {
      this.busy.set(false);
    }
  }
}
