import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { STATUS_LABEL } from '../../core/format';
import { Icon, MedoraIconName } from './icon';

/** Status tag using the original design's three tag colours (.ok / .bl / .or) plus the danger tone. */
@Component({
  selector: 'm-status',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="m-tag" [class]="tone()">{{ label() }}</span>`,
})
export class StatusTag {
  readonly value = input.required<string>();
  protected readonly label = computed(() => STATUS_LABEL[this.value()] ?? this.value());
  protected readonly tone = computed(() => {
    switch (this.value()) {
      case 'Confirmed': return 'info';
      case 'CheckedIn': case 'Pending': return 'warn';
      case 'Completed': case 'Paid': return 'ok';
      case 'Cancelled': case 'NoShow': return 'danger';
      default: return 'neutral';
    }
  });
}

/** Stat card from the original dashboard (icon tile + label + number). */
@Component({
  selector: 'm-stat',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-card stat">
      <div class="m-avatar tile"><m-icon [name]="icon()" /></div>
      <div><div class="m-muted">{{ label() }}</div><div class="num">{{ value() }}</div></div>
    </div>`,
  styles: `
    .stat { padding: 20px; display: flex; align-items: center; gap: 16px; height: 100%; box-sizing: border-box; }
    .tile { width: 44px; height: 44px; border-radius: 10px; }
    .num { font-size: 28px; font-weight: 700; }
  `,
})
export class StatCard {
  readonly icon = input.required<MedoraIconName>();
  readonly label = input.required<string>();
  readonly value = input.required<string | number>();
}

/** Centered loading / empty states in the Medora style. */
@Component({
  selector: 'm-empty',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<div class="m-card empty"><p class="m-muted">{{ text() }}</p><ng-content /></div>`,
  styles: `.empty { padding: 32px; text-align: center; display: flex; flex-direction: column; gap: 12px; align-items: center; }`,
})
export class EmptyState { readonly text = input('Nothing to show yet.'); }
