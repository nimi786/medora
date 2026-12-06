import { NgTemplateOutlet } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { NzDrawerModule } from 'ng-zorro-antd/drawer';
import { AuthService } from '../core/auth.service';
import { Icon } from '../shared/ui/icon';
import { Logo } from '../shared/ui/logo';
import { NAV } from './nav-items';

/**
 * Shared application shell reproducing the original design: 240px white sidebar, 64px header,
 * 32px content padding and 1100px max width. Below 800px the sidebar becomes an NG-ZORRO drawer
 * (the original export simply hid it, leaving no navigation on mobile).
 */
@Component({
  selector: 'm-app-shell',
  imports: [NgTemplateOutlet, RouterOutlet, RouterLink, RouterLinkActive, NzDrawerModule, Icon, Logo],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './app-shell.html',
  styleUrl: './app-shell.scss',
})
export class AppShell implements OnInit {
  private readonly router = inject(Router);
  private readonly http = inject(HttpClient);
  protected readonly auth = inject(AuthService);

  protected readonly nav = computed(() => NAV[this.auth.role() ?? 'Patient']);
  protected readonly drawerOpen = signal(false);
  protected readonly unread = signal(0);

  /** Header title comes from the deepest active route's `data.heading`. */
  protected readonly heading = toSignal(
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd), map(() => this.deepestHeading())),
    { initialValue: this.deepestHeading() },
  );

  protected readonly userName = computed(() => {
    const u = this.auth.user();
    if (!u) return 'Guest';
    return (u.role === 'Doctor' ? 'Dr. ' : '') + `${u.firstName} ${u.lastName}`;
  });
  protected readonly userRole = computed(() => this.auth.role() ?? 'Not signed in');
  protected readonly initials = computed(() => {
    const u = this.auth.user();
    return u ? (u.firstName[0] + (u.lastName[0] ?? '')).toUpperCase() : 'G';
  });

  constructor() {
    // Refresh the unread badge after every navigation and every 30 seconds.
    const sub = this.router.events.pipe(filter((e) => e instanceof NavigationEnd)).subscribe(() => this.loadUnread());
    const timer = setInterval(() => this.loadUnread(), 30_000);
    inject(DestroyRef).onDestroy(() => { sub.unsubscribe(); clearInterval(timer); });
  }

  // The first NavigationEnd (handled in the constructor) already loads the badge; no extra call on init.
  ngOnInit(): void { /* intentionally empty */ }

  protected openDrawer(): void { this.drawerOpen.set(true); }
  protected closeDrawer(): void { this.drawerOpen.set(false); }
  protected async logout(): Promise<void> { this.closeDrawer(); await this.auth.logout(); }

  private loadUnread(): void {
    if (!this.auth.isSignedIn()) return;
    this.http.get<{ count: number }>('/api/notifications/unread-count').subscribe({ next: (r) => this.unread.set(r.count), error: () => {} });
  }

  /**
   * Reads the router's state snapshot (always defined) rather than ActivatedRoute.snapshot, which is
   * still undefined while the shell is being constructed during the first navigation.
   */
  private deepestHeading(): string {
    let r = this.router.routerState.snapshot.root;
    while (r.firstChild) r = r.firstChild;
    return (r.data?.['heading'] as string | undefined) ?? '';
  }
}
