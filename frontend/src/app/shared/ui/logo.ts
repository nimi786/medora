import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** The original Medora logo (inline SVG copied from design-reference). */
@Component({
  selector: 'm-logo',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="logo" [class.large]="size() === 'large'">
      <svg width="32" height="32" viewBox="0 0 32 32" aria-hidden="true">
        <rect width="32" height="32" rx="8" fill="#2563EB"></rect>
        <path d="M16 7v8M12 11h8" stroke="#fff" stroke-width="2.5" stroke-linecap="round"></path>
        <path d="M6 21h6l2-4 3 8 2-4h7" stroke="#5EEAD4" stroke-width="2" fill="none"
              stroke-linecap="round" stroke-linejoin="round"></path>
      </svg>
      @if (size() === 'large') {
        <span class="word-large">MEDORA</span>
      } @else {
        <span class="text">
          <span class="word">MEDORA</span>
          <span class="tagline">Be Healthy, Be Happy</span>
        </span>
      }
    </span>
  `,
  styles: `
    .logo { display: flex; align-items: center; gap: 10px; }
    .logo.large { gap: 12px; }
    .text { display: flex; flex-direction: column; }
    .word { font-weight: 700; font-size: 18px; letter-spacing: .5px; color: #1D4ED8; line-height: 1.2; }
    .tagline { font-size: 11px; color: #64748B; }
    .word-large { font-size: 28px; font-weight: 700; color: #1D4ED8; letter-spacing: 1px; }
  `,
})
export class Logo {
  /** 'compact' = sidebar version with tagline; 'large' = login page wordmark. */
  readonly size = input<'compact' | 'large'>('compact');
}
