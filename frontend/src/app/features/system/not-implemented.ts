import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';

/**
 * Honest placeholder for routes whose features are scheduled for later phases.
 * It never shows sample data, so it can't be mistaken for a working feature.
 */
@Component({
  selector: 'm-not-implemented',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="m-card panel">
      <span class="m-tag warn">Not implemented yet</span>
      <h1 class="title">{{ data['heading'] }}</h1>
      <p class="m-muted">This screen is scheduled for <b>{{ data['phase'] }}</b> of the Medora development plan.</p>
      <a class="m-link" routerLink="/status">View system status</a>
    </section>
  `,
  styles: `
    .panel { padding: 24px; display: flex; flex-direction: column; gap: 12px; align-items: flex-start; }
    .title { font-size: 20px; font-weight: 600; }
  `,
})
export class NotImplemented {
  protected readonly data = inject(ActivatedRoute).snapshot.data;
}
