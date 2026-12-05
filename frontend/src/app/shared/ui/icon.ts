import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * Stroke icons copied from the original design (24px grid, 1.8 stroke, currentColor).
 * Bundled inline, so they work offline during the demonstration.
 */
export const MEDORA_ICONS = {
  dashboard: 'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
  search: 'M11 4a7 7 0 100 14 7 7 0 000-14zM21 21l-5-5',
  calendar: 'M3 5h18v16H3zM3 10h18M8 3v4M16 3v4',
  bell: 'M6 16V11a6 6 0 1112 0v5l2 2H4zM10 21h4',
  user: 'M12 12a4 4 0 100-8 4 4 0 000 8zM4 21a8 8 0 0116 0',
  logout: 'M9 21H4V3h5M16 17l5-5-5-5M21 12H9',
  check: 'M5 12l5 5 9-10',
  heart: 'M12 21s-8-5-8-11a4 4 0 018-1 4 4 0 018 1c0 6-8 11-8 11z',
  pulse: 'M3 12h4l2-5 4 10 2-5h6',
  drop: 'M12 3c4 5 6 8 6 11a6 6 0 01-12 0c0-3 2-6 6-11z',
  child: 'M12 12a4 4 0 100-8 4 4 0 000 8zM5 21a7 7 0 0114 0',
  // Extensions in the same style (not in the four original screens):
  menu: 'M4 6h16M4 12h16M4 18h16',
  activity: 'M22 12h-4l-3 9L9 3l-3 9H2',
  video: 'M3 7h12v10H3zM15 10l6-3v10l-6-3',
} as const;

export type MedoraIconName = keyof typeof MEDORA_ICONS;

@Component({
  selector: 'm-icon',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { style: 'display:inline-flex' },
  template: `
    <svg [attr.width]="size()" [attr.height]="size()" viewBox="0 0 24 24" fill="none" stroke="currentColor"
         stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
      <path [attr.d]="path()"></path>
    </svg>
  `,
})
export class Icon {
  readonly name = input.required<MedoraIconName>();
  readonly size = input(20);
  protected readonly path = computed(() => MEDORA_ICONS[this.name()]);
}
