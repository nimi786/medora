import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { AuthService } from '../../core/auth.service';
import { Icon } from '../../shared/ui/icon';
import { Logo } from '../../shared/ui/logo';

/** In-page sections of the landing page (plain fragment links, so they work without the router). */
export const LANDING_SECTIONS = [
  { id: 'services', label: 'Services' },
  { id: 'booking', label: 'Book an Appointment' },
  { id: 'online', label: 'Online Consultation' },
  { id: 'about', label: 'About' },
] as const;

/**
 * Public navigation bar (decision D14). Signed-out visitors see Sign In / Register; signed-in users see a link to
 * their own dashboard. On small screens the links collapse into a menu panel opened by an accessible button.
 */
@Component({
  selector: 'm-landing-header',
  imports: [RouterLink, NzButtonModule, Logo, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="bar">
      <div class="in">
        <a routerLink="/" class="home" aria-label="Medora home"><m-logo /></a>
        <nav class="links" aria-label="Page sections">
          @for (s of sections; track s.id) { <a [href]="'#' + s.id">{{ s.label }}</a> }
        </nav>
        <div class="acts">
          @if (signedIn()) {
            <a nz-button nzType="primary" [routerLink]="home()">Go to Dashboard</a>
          } @else {
            <a nz-button class="m-btn-secondary" routerLink="/login">Sign In</a>
            <a nz-button nzType="primary" routerLink="/register">Register</a>
          }
        </div>
        <button type="button" class="menu" [attr.aria-expanded]="open()" aria-controls="landing-menu"
                [attr.aria-label]="open() ? 'Close menu' : 'Open menu'" (click)="open.set(!open())">
          <m-icon name="menu" />
        </button>
      </div>
      @if (open()) {
        <div id="landing-menu" class="panel">
          @for (s of sections; track s.id) { <a [href]="'#' + s.id" (click)="open.set(false)">{{ s.label }}</a> }
          @if (signedIn()) {
            <a nz-button nzType="primary" nzBlock [routerLink]="home()">Go to Dashboard</a>
          } @else {
            <a nz-button class="m-btn-secondary" nzBlock routerLink="/login">Sign In</a>
            <a nz-button nzType="primary" nzBlock routerLink="/register">Register</a>
          }
        </div>
      }
    </header>
  `,
  styles: `
    @use 'styles/tokens' as t;
    .bar { position: sticky; top: 0; z-index: 10; background: t.$card; border-bottom: 1px solid t.$border; }
    .in { max-width: t.$content-max; margin: 0 auto; height: t.$header-height; padding: 0 t.$content-padding;
      display: flex; align-items: center; gap: 24px; box-sizing: border-box; }
    .home { text-decoration: none; }
    .links { display: flex; gap: 24px; margin-left: auto;
      a { color: t.$text-nav; font-size: 14px; font-weight: 500; text-decoration: none; &:hover { color: t.$primary-dark; } } }
    .acts { display: flex; gap: 8px; }
    .menu { display: none; margin-left: auto; width: 44px; height: 44px; border: 1px solid t.$border; border-radius: t.$radius-control;
      background: t.$card; color: t.$text; cursor: pointer; align-items: center; justify-content: center; }
    .panel { display: none; }
    @media (max-width: 960px) { .links { display: none; } .acts { margin-left: auto; } }
    @media (max-width: t.$bp-mobile) {
      .in { padding: 0 16px; }
      .acts { display: none; }
      .menu { display: inline-flex; }
      .panel { display: flex; flex-direction: column; gap: 8px; padding: 8px 16px 16px; border-top: 1px solid t.$border;
        a:not(.ant-btn) { padding: 12px 4px; color: t.$text; font-weight: 500; text-decoration: none; } }
    }
  `,
})
export class LandingHeader {
  private readonly auth = inject(AuthService);
  protected readonly sections = LANDING_SECTIONS;
  protected readonly open = signal(false);
  protected readonly signedIn = this.auth.isSignedIn;
  protected readonly home = computed(() => this.auth.homeFor(this.auth.role()));
}
