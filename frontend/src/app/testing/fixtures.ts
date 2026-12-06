import { Appointment } from '../core/models';

/** Fictional test data for unit tests only (not imported by the application). */
const MIN = 60_000;

export function iso(offsetMinutes: number): string {
  return new Date(Date.now() + offsetMinutes * MIN).toISOString();
}

export function appointment(overrides: Partial<Appointment> = {}): Appointment {
  return {
    id: 5, reference: 'MED-TEST-0005', status: 'Confirmed', startAt: iso(5), endAt: iso(35), reason: null, channel: 'Online',
    doctor: { id: 3, name: 'Dr. Test Doctor', specialization: 'General Medicine', title: 'General Physician', fee: 2500 },
    patient: { id: 8, name: 'Test Patient', email: 'patient@example.test', phone: null },
    paymentStatus: 'Pending', amountPaid: null, paymentMethod: null, checkedInAt: null, cancelReason: null,
    hasMedicalRecord: false, canPatientChange: false,
    consultationType: 'InPerson', hasMeetingLink: false, joinOpensAt: null, joinClosesAt: null,
    ...overrides,
  };
}

/** An online consultation whose join window is open now (opened 10 minutes ago, closes in 65 minutes). */
export function onlineNow(overrides: Partial<Appointment> = {}): Appointment {
  return appointment({ consultationType: 'Online', hasMeetingLink: true, joinOpensAt: iso(-10), joinClosesAt: iso(65), ...overrides });
}

/** A fictional participant link in the allowed format; it does not point to a real meeting. */
export const TEST_MEETING_URL = 'https://zoom.us/j/1234567890?pwd=TestOnly';
