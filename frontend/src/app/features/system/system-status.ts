import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { HealthResponse, HealthService } from '../../core/health.service';

/** Phase 2 connectivity check: Angular → dev proxy → ASP.NET Core API → SQL Server LocalDB. */
@Component({
  selector: 'm-system-status',
  imports: [DatePipe, NzButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div>
      <h1 class="title">System Status</h1>
      <p class="m-muted intro">Live check of the frontend, API and database connection.</p>
    </div>

    <section class="m-card panel" aria-live="polite">
      @if (loading()) {
        <p class="m-muted">Checking…</p>
      } @else if (error(); as err) {
        <span class="m-tag warn">Unreachable</span>
        <p class="detail">{{ err }}</p>
        <p class="m-muted">Is the backend running? Start it with: dotnet run --project backend/Medora.Api --launch-profile https</p>
      } @else if (health(); as h) {
        <span class="m-tag" [class.ok]="h.status === 'Healthy'" [class.warn]="h.status !== 'Healthy'">{{ h.status }}</span>
        <dl class="grid">
          <dt class="m-muted">API</dt><dd>{{ h.service }}</dd>
          <dt class="m-muted">Database</dt><dd>{{ h.database.name }} ({{ h.database.canConnect ? 'connected' : 'not connected' }})</dd>
          <dt class="m-muted">Compatibility level</dt><dd>{{ h.database.compatibilityLevel }}</dd>
          <dt class="m-muted">SQL Server version</dt><dd>{{ h.database.serverVersion }}</dd>
          <dt class="m-muted">Pending migrations</dt><dd>{{ h.database.pendingMigrations }}</dd>
          <dt class="m-muted">Clinic time ({{ h.timeZone }})</dt><dd>{{ h.clinicTime | date: 'EEEE, d MMMM y · hh:mm a' : '+0530' }}</dd>
        </dl>
      }
      <button nz-button class="m-btn-secondary refresh" type="button" (click)="refresh()">Check again</button>
    </section>
  `,
  styles: `
    .title { font-size: 28px; font-weight: 700; }
    .intro { margin-top: 4px; font-size: 15px; }
    .panel { padding: 24px; display: flex; flex-direction: column; gap: 16px; align-items: flex-start; }
    .grid { display: grid; grid-template-columns: auto 1fr; gap: 10px 24px; margin: 0; font-size: 14px; }
    dd { margin: 0; font-weight: 600; }
    .detail { font-size: 14px; }
  `,
})
export class SystemStatus implements OnInit {
  private readonly healthService = inject(HealthService);

  protected readonly health = signal<HealthResponse | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly loading = signal(true);

  ngOnInit(): void { this.refresh(); }

  protected refresh(): void {
    this.loading.set(true);
    this.error.set(null);
    this.healthService.check().subscribe({
      next: (h) => { this.health.set(h); this.loading.set(false); },
      error: (e: HttpErrorResponse) => {
        // A 503 still carries a health body describing the database problem.
        if (e.status === 503 && e.error?.status) { this.health.set(e.error as HealthResponse); }
        else { this.error.set(`The API could not be reached (HTTP ${e.status || 'network error'}).`); }
        this.loading.set(false);
      },
    });
  }
}
