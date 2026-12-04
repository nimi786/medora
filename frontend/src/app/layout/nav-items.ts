import { Role } from '../core/models';
import { MedoraIconName } from '../shared/ui/icon';

export interface NavItem {
  label: string;
  icon: MedoraIconName;
  link: string;
}

/** Patient navigation exactly as in the original design sidebar; staff menus follow the same style. */
export const NAV: Record<Role, NavItem[]> = {
  Patient: [
    { label: 'Dashboard', icon: 'dashboard', link: '/patient/dashboard' },
    { label: 'Find Doctors', icon: 'search', link: '/patient/doctors' },
    { label: 'My Appointments', icon: 'calendar', link: '/patient/appointments' },
    { label: 'Notifications', icon: 'bell', link: '/notifications' },
    { label: 'My Profile', icon: 'user', link: '/patient/profile' },
  ],
  Doctor: [
    { label: 'Dashboard', icon: 'dashboard', link: '/doctor/dashboard' },
    { label: 'Appointments', icon: 'calendar', link: '/doctor/appointments' },
    { label: 'My Patients', icon: 'user', link: '/doctor/patients' },
    { label: 'Schedule & Leave', icon: 'activity', link: '/doctor/schedule' },
    { label: 'Reports', icon: 'pulse', link: '/reports' },
    { label: 'Notifications', icon: 'bell', link: '/notifications' },
    { label: 'My Profile', icon: 'user', link: '/doctor/profile' },
  ],
  Receptionist: [
    { label: 'Dashboard', icon: 'dashboard', link: '/reception/dashboard' },
    { label: 'Appointments', icon: 'calendar', link: '/reception/appointments' },
    { label: 'Book Appointment', icon: 'check', link: '/reception/book' },
    { label: 'Patients', icon: 'user', link: '/reception/patients' },
    { label: 'Doctors', icon: 'heart', link: '/reception/doctors' },
    { label: 'Reports', icon: 'pulse', link: '/reports' },
    { label: 'Message Log', icon: 'bell', link: '/reception/messages' },
    { label: 'My Profile', icon: 'user', link: '/reception/profile' },
  ],
};

/** @deprecated kept for the Phase 2 unit test; use NAV.Patient. */
export const PATIENT_NAV = NAV.Patient;
