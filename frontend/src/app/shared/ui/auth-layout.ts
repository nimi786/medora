import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Logo } from './logo';

/**
 * The split layout of the original Login design (design-reference/Main.dc.html), reused by every auth screen.
 * The "Back to Home" link returns to the public landing page (decision D14).
 */
@Component({
  selector: 'm-auth-layout',
  imports: [Logo, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="login">
      <section class="intro">
        <a class="back m-link" routerLink="/">&larr; Back to Home</a>
        <m-logo size="large" />
        <div>
          <h1>Smart Clinic<br />Appointment System</h1>
          <p class="tagline">Be Healthy, Be Happy</p>
          <p class="lead">Simple and convenient clinic appointments for everyone.</p>
        </div>
        <svg width="160" height="120" viewBox="0 0 160 120" aria-hidden="true">
          <rect x="40" y="20" width="100" height="90" rx="12" fill="#fff" stroke="#BFDBFE" stroke-width="2"></rect>
          <path d="M40 48h100" stroke="#BFDBFE" stroke-width="2"></path>
          <rect x="58" y="62" width="20" height="16" rx="3" fill="#2563EB"></rect>
          <rect x="90" y="62" width="20" height="16" rx="3" fill="#BFDBFE"></rect>
          <rect x="58" y="86" width="20" height="14" rx="3" fill="#BFDBFE"></rect>
          <circle cx="34" cy="34" r="16" fill="#14B8A6"></circle>
          <path d="M34 27v14M27 34h14" stroke="#fff" stroke-width="3" stroke-linecap="round"></path>
        </svg>
      </section>
      <section class="form-side">
        <div class="m-card panel"><ng-content /></div>
      </section>
    </div>
  `,
  styleUrl: './auth-layout.scss',
})
export class AuthLayout {}
