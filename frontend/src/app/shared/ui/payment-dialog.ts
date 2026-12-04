import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzModalModule } from 'ng-zorro-antd/modal';
import { LkrPipe } from '../../core/format';
import { problemMessage } from '../../core/http';
import { Appointment } from '../../core/models';

/**
 * SIMULATED consultation-fee payment (decision D4). There are deliberately NO card fields: no card data is ever
 * collected. The user chooses the simulated outcome so both success and decline can be demonstrated.
 */
@Component({
  selector: 'm-payment-dialog',
  imports: [NzModalModule, NzButtonModule, LkrPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <nz-modal [nzVisible]="!!appointment()" nzTitle="Pay consultation fee" [nzFooter]="null" (nzOnCancel)="closed.emit(false)">
      <ng-container *nzModalContent>
        @if (appointment(); as a) {
          <div class="sim">SIMULATED PAYMENT — demonstration only. No real money is charged and no card details are collected.</div>
          <dl class="grid">
            <dt class="m-muted">Appointment</dt><dd>{{ a.reference }}</dd>
            <dt class="m-muted">Doctor</dt><dd>{{ a.doctor.name }}</dd>
            <dt class="m-muted">Amount</dt><dd class="amt">{{ a.doctor.fee | lkr }}</dd>
          </dl>
          @if (error()) { <p class="err" role="alert">{{ error() }}</p> }
          <div class="actions">
            <button nz-button nzType="primary" [nzLoading]="busy()" (click)="pay('success')">Simulate successful payment</button>
            <button nz-button class="m-btn-danger" [disabled]="busy()" (click)="pay('fail')">Simulate declined payment</button>
          </div>
          <p class="m-muted note">You can also pay in cash at reception.</p>
        }
      </ng-container>
    </nz-modal>
  `,
  styles: `
    .sim { background: #FEF3C7; color: #92400E; border-radius: 8px; padding: 10px 12px; font-size: 13px; font-weight: 600; margin-bottom: 16px; }
    .grid { display: grid; grid-template-columns: auto 1fr; gap: 8px 16px; margin: 0 0 16px; font-size: 14px; }
    dd { margin: 0; font-weight: 600; text-align: right; } .amt { font-size: 18px; }
    .actions { display: flex; flex-direction: column; gap: 8px; }
    .err { color: #B91C1C; font-size: 14px; margin-bottom: 12px; } .note { margin-top: 12px; text-align: center; }
  `,
})
export class PaymentDialog {
  private readonly http = inject(HttpClient);
  readonly appointment = input<Appointment | null>(null);
  /** Emits true when paid, false when closed without paying. */
  readonly closed = output<boolean>();
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async pay(outcome: 'success' | 'fail'): Promise<void> {
    const a = this.appointment(); if (!a) return;
    this.busy.set(true); this.error.set(null);
    try {
      await firstValueFrom(this.http.post(`/api/appointments/${a.id}/payments/simulated`, { outcome }));
      this.closed.emit(true);
    } catch (e) { this.error.set(problemMessage(e)); }
    finally { this.busy.set(false); }
  }
}
