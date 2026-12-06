import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { AuthService } from '../../core/auth.service';
import { ClinicFeaturesService } from '../../core/clinic-features';
import { Icon, MedoraIconName } from '../../shared/ui/icon';
import { Logo } from '../../shared/ui/logo';
import { LANDING_SECTIONS, LandingHeader } from './landing-header';

/**
 * Online video consultation (Requirement 4, decision D17) through EXTERNAL Zoom meeting links. Enabled publicly in
 * Phase 6 after the team's real end-to-end Zoom test (5 Dec 2026). The clinic can still switch new online bookings off
 * on the server (Clinic:OnlineConsultationEnabled); the page then says so and offers an in-person visit instead.
 */
export const ONLINE_CONSULTATION_AVAILABLE = true;

interface Service { name: string; icon: MedoraIconName; text: string; }
interface Step { icon: MedoraIconName; title: string; text: string; }

/**
 * Public landing page at "/" (decision D14). Its only API call is the anonymous, read-only GET /api/clinic/features
 * (Phase 6); if it fails the page still works. Every protected route and guard is unchanged. Built only from the existing tokens, logo and icons.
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

  private readonly features = inject(ClinicFeaturesService);
  /** Shown unless the server reports online booking switched off (unknown = shown; the server still decides). */
  protected readonly onlineAvailable = computed(() => ONLINE_CONSULTATION_AVAILABLE && this.features.online() !== false);

  constructor() { void this.features.load(); }

  /** "Book Online Consultation" goes into the authenticated booking flow with the online type preselected. */
  protected readonly onlineLink = computed((): { path: string; query: Record<string, string> } => {
    const role = this.auth.role();
    if (!role) return { path: '/login', query: { returnUrl: '/patient/doctors?type=online' } };
    return role === 'Patient' ? { path: '/patient/doctors', query: { type: 'online' } } : { path: this.auth.homeFor(role), query: {} };
  });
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
