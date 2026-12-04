import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { ClinicDatePipe } from '../../core/format';
import { AppNotification } from '../../core/models';
import { EmptyState } from '../../shared/ui/bits';
import { Icon } from '../../shared/ui/icon';

/** Persistent in-app notifications (all roles). */
@Component({
  selector: 'm-notifications',
  imports: [NzButtonModule, ClinicDatePipe, EmptyState, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="m-head"><div><h1 class="m-page-title">Notifications</h1><p class="m-page-sub">Confirmations, reminders, changes and payments.</p></div>
      @if (unread() > 0) { <button nz-button class="m-btn-secondary" (click)="readAll()">Mark all as read</button> }</div>
    <div class="list">
      @for (n of items(); track n.id) {
        <button type="button" class="m-card item" [class.unread]="!n.isRead" (click)="read(n)">
          <span class="m-avatar ic"><m-icon [name]="n.type.includes('Reminder') ? 'bell' : n.type.includes('Payment') ? 'check' : 'calendar'" /></span>
          <span class="txt"><span class="t">{{ n.title }}</span><span class="msg">{{ n.message }}</span>
            <span class="m-muted">{{ n.createdAt | clinic: 'd MMM y · hh:mm a' }}</span></span>
          @if (!n.isRead) { <span class="dot" aria-label="Unread"></span> }
        </button>
      } @empty { <m-empty text="You have no notifications yet." /> }
    </div>
  `,
  styles: `
    :host { display: contents; } .list { display: flex; flex-direction: column; gap: 12px; }
    .item { padding: 16px; display: flex; gap: 12px; align-items: flex-start; text-align: left; font: inherit; color: inherit; cursor: pointer; width: 100%; }
    .item.unread { border-color: #BFDBFE; background: #F8FBFF; }
    .ic { width: 40px; height: 40px; border-radius: 10px; } .txt { display: flex; flex-direction: column; gap: 2px; flex: 1; }
    .t { font-weight: 600; } .msg { font-size: 14px; } .dot { width: 8px; height: 8px; border-radius: 4px; background: #DC2626; margin-top: 6px; }
  `,
})
export class Notifications implements OnInit {
  private readonly http = inject(HttpClient);
  protected readonly items = signal<AppNotification[]>([]);
  protected readonly unread = signal(0);

  ngOnInit(): void { void this.load(); }

  private async load(): Promise<void> {
    const list = await firstValueFrom(this.http.get<AppNotification[]>('/api/notifications'));
    this.items.set(list); this.unread.set(list.filter((n) => !n.isRead).length);
  }

  protected async read(n: AppNotification): Promise<void> {
    if (n.isRead) return;
    await firstValueFrom(this.http.post(`/api/notifications/${n.id}/read`, {}));
    await this.load();
  }

  protected async readAll(): Promise<void> { await firstValueFrom(this.http.post('/api/notifications/read-all', {})); await this.load(); }
}
