import { Routes } from '@angular/router';
import { guestGuard, roleGuard, signedInGuard } from './core/guards';

const auth = () => import('./features/auth/auth-pages');

/**
 * Each original screen has its own route (fixing the prototype's merged pages). Feature screens are lazy-loaded
 * to keep the first page small (NFR-02). Guards only shape navigation — the API enforces every permission.
 */
export const routes: Routes = [
  // Public landing page (decision D14). No guard: anonymous visitors and signed-in users can both open it.
  { path: '', pathMatch: 'full', title: 'Medora – Smart Clinic Appointment System', loadComponent: () => import('./features/public/landing').then((m) => m.Landing) },
  { path: 'login', title: 'Sign in · Medora', canActivate: [guestGuard], loadComponent: () => import('./features/auth/login/login').then((m) => m.Login) },
  { path: 'register', title: 'Create an Account · Medora', canActivate: [guestGuard], loadComponent: () => auth().then((m) => m.Register) },
  { path: 'verify-email', title: 'Verify email · Medora', loadComponent: () => auth().then((m) => m.VerifyEmail) },
  { path: 'forgot-password', title: 'Forgot password · Medora', loadComponent: () => auth().then((m) => m.ForgotPassword) },
  { path: 'reset-password', title: 'Reset password · Medora', loadComponent: () => auth().then((m) => m.SetPassword), data: { mode: 'reset' } },
  { path: 'accept-invitation', title: 'Activate your account · Medora', loadComponent: () => auth().then((m) => m.SetPassword), data: { mode: 'invitation' } },
  { path: 'dev/mailbox', title: 'Development mailbox · Medora', loadComponent: () => auth().then((m) => m.DevMailbox) },
  // Backward-compatible redirects for the former Receptionist URLs (decision D15). Query parameters are kept,
  // and the Admin area's own guards still apply after the redirect.
  { path: 'reception', pathMatch: 'full', redirectTo: 'admin/dashboard' },
  { path: 'reception/doctors/:doctorId/schedule', redirectTo: 'admin/doctors/:doctorId/schedule' },
  { path: 'reception/book/:doctorId', redirectTo: 'admin/book/:doctorId' },
  { path: 'reception/:page', redirectTo: 'admin/:page' },
  { path: 'admin', pathMatch: 'full', redirectTo: 'admin/dashboard' },
  {
    path: '',
    canActivate: [signedInGuard],
    loadComponent: () => import('./layout/app-shell').then((m) => m.AppShell),
    children: [
      { path: 'status', title: 'System Status · Medora', data: { heading: 'System Status' }, loadComponent: () => import('./features/system/system-status').then((m) => m.SystemStatus) },
      { path: 'notifications', title: 'Notifications · Medora', data: { heading: 'Notifications' }, loadComponent: () => import('./features/shared/notifications').then((m) => m.Notifications) },
      { path: 'reports', title: 'Reports · Medora', data: { heading: 'Reports' }, canActivate: [roleGuard('Doctor', 'Admin')], loadComponent: () => import('./features/shared/reports').then((m) => m.Reports) },

      // ---------- Patient ----------
      {
        path: 'patient', canActivate: [roleGuard('Patient')], children: [
          { path: 'dashboard', title: 'Dashboard · Medora', data: { heading: 'Dashboard' }, loadComponent: () => import('./features/patient/patient-dashboard').then((m) => m.PatientDashboard) },
          { path: 'doctors', title: 'Find Doctors · Medora', data: { heading: 'Find Doctors' }, loadComponent: () => import('./features/patient/find-doctors').then((m) => m.FindDoctors) },
          { path: 'book/:doctorId', title: 'Book Appointment · Medora', data: { heading: 'Doctors / Book Appointment' }, loadComponent: () => import('./features/patient/book-appointment').then((m) => m.BookAppointment) },
          { path: 'appointments', title: 'My Appointments · Medora', data: { heading: 'My Appointments' }, loadComponent: () => import('./features/patient/my-appointments').then((m) => m.MyAppointments) },
          { path: 'profile', title: 'My Profile · Medora', data: { heading: 'My Profile' }, loadComponent: () => import('./features/shared/profile').then((m) => m.Profile) },
        ],
      },

      // ---------- Doctor ----------
      {
        path: 'doctor', canActivate: [roleGuard('Doctor')], children: [
          { path: 'dashboard', title: 'Dashboard · Medora', data: { heading: 'Dashboard' }, loadComponent: () => import('./features/doctor/doctor-pages').then((m) => m.DoctorDashboard) },
          { path: 'appointments', title: 'Appointments · Medora', data: { heading: 'Appointments' }, loadComponent: () => import('./features/doctor/doctor-pages').then((m) => m.DoctorAppointments) },
          { path: 'consultation/:id', title: 'Consultation · Medora', data: { heading: 'Appointments / Consultation' }, loadComponent: () => import('./features/doctor/doctor-pages').then((m) => m.Consultation) },
          { path: 'patients', title: 'My Patients · Medora', data: { heading: 'My Patients' }, loadComponent: () => import('./features/doctor/doctor-pages').then((m) => m.DoctorPatients) },
          { path: 'schedule', title: 'Schedule · Medora', data: { heading: 'Schedule & Leave' }, loadComponent: () => import('./features/doctor/doctor-pages').then((m) => m.Schedule) },
          { path: 'profile', title: 'My Profile · Medora', data: { heading: 'My Profile' }, loadComponent: () => import('./features/shared/profile').then((m) => m.Profile) },
        ],
      },

      // ---------- Admin (formerly Receptionist, decision D15) ----------
      {
        path: 'admin', canActivate: [roleGuard('Admin')], children: [
          { path: 'dashboard', title: 'Dashboard · Medora', data: { heading: 'Dashboard' }, loadComponent: () => import('./features/admin/admin-pages').then((m) => m.AdminDashboard) },
          { path: 'appointments', title: 'Appointments · Medora', data: { heading: 'Appointments' }, loadComponent: () => import('./features/admin/admin-pages').then((m) => m.AdminAppointments) },
          { path: 'book', title: 'Book Appointment · Medora', data: { heading: 'Book Appointment / Choose Doctor' }, loadComponent: () => import('./features/patient/find-doctors').then((m) => m.FindDoctors) },
          { path: 'book/:doctorId', title: 'Book Appointment · Medora', data: { heading: 'Book Appointment' }, loadComponent: () => import('./features/patient/book-appointment').then((m) => m.BookAppointment) },
          { path: 'patients', title: 'Patients · Medora', data: { heading: 'Patients' }, loadComponent: () => import('./features/admin/admin-pages').then((m) => m.AdminPatients) },
          { path: 'doctors', title: 'Doctors · Medora', data: { heading: 'Doctors' }, loadComponent: () => import('./features/admin/admin-pages').then((m) => m.AdminDoctors) },
          { path: 'doctors/:doctorId/schedule', title: 'Doctor Schedule · Medora', data: { heading: 'Doctors / Schedule' }, loadComponent: () => import('./features/doctor/doctor-pages').then((m) => m.Schedule) },
          { path: 'messages', title: 'Message Log · Medora', data: { heading: 'Message Log' }, loadComponent: () => import('./features/admin/admin-pages').then((m) => m.MessageLog) },
          { path: 'profile', title: 'My Profile · Medora', data: { heading: 'My Profile' }, loadComponent: () => import('./features/shared/profile').then((m) => m.Profile) },
        ],
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
