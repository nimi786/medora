import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { AuthService } from '../../core/auth.service';
import { Icon, MedoraIconName } from '../../shared/ui/icon';
import { Logo } from '../../shared/ui/logo';
import { LANDING_SECTIONS, LandingHeader } from './landing-header';

/**
 * Online video consultation (Requirement 4, decision D17) is NOT implemented yet. While this is false the landing
 * page only announces it as "coming soon" and offers no way to book it. Switch it on only after the feature has been
 * implemented and tested end to end.
 */
export const ONLINE_CONSULTATION_AVAILABLE = false;

interface Service { name: string; icon: MedoraIconName; text: string; }
interface Step { icon: MedoraIconName; title: string; text: string; }

/**
 * Public landing page at "/" (decision D14). Static content only: it makes no API calls, so it works for anonymous
 * visitors, and every protected route and guard is unchanged. Built only from the existing tokens, logo and icons.
 */
@Component({
  selector: 'm-landing',
  imports: [RouterLink, NzButtonModule, Icon, Logo, LandingHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './landing.html',
  styleUrl: './landing.scss',
})
export class Landing {
  private readonly auth = inject(AuthService);

  protected readonly onlineAvailable = ONLINE_CONSULTATION_AVAILABLE;
  protected readonly sections = LANDING_SECTIONS;
  protected readonly year = new Date().getFullYear();
  protected readonly signedIn = this.auth.isSignedIn;

  /** Where "Book an Appointment" leads: patients go straight to doctor search, everyone else to the right place. */
  protected readonly bookLink = computed(() => {
    const role = this.auth.role();
    if (!role) return '/register';
    return role === 'Patient' ? '/patient/doctors' : this.auth.homeFor(role);
  });
  protected readonly dashboardLink = computed(() => this.auth.homeFor(this.auth.role()));

  /** The clinic's specializations (the same four as the seeded reference data). */
  protected readonly services: Service[] = [
    { name: 'General Medicine', icon: 'heart', text: 'Everyday health concerns, check-ups and ongoing care from our general physicians.' },
    { name: 'Cardiology', icon: 'pulse', text: 'Heart health assessments and follow-up care with our cardiologists.' },
    { name: 'Dermatology', icon: 'drop', text: 'Care for skin, hair and nail conditions from our dermatologists.' },
    { name: 'Pediatrics', icon: 'child', text: 'Gentle, attentive care for babies, children and teenagers.' },
  ];

  protected readonly steps: Step[] = [
    { icon: 'search', title: 'Find a doctor', text: 'Search by name or specialization and view each doctor’s profile and fee.' },
    { icon: 'calendar', title: 'Choose a time', text: 'Pick a free slot. Booked times are never offered twice.' },
    { icon: 'check', title: 'Get confirmation', text: 'Receive your booking reference, notifications and reminders.' },
  ];

  protected readonly highlights = [
    'See real-time doctor availability',
    'Book, reschedule or cancel online',
    'Appointment reminders and notifications',
  ];
}
