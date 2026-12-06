// Types mirroring the Medora API DTOs (backend/Medora.Api/Features/**).
/** Exactly three roles. 'Admin' is the former Receptionist role (decision D15). */
export type Role = 'Patient' | 'Doctor' | 'Admin';

export interface Me { id: string; email: string; firstName: string; lastName: string; role: Role; }

export interface Specialization { id: number; name: string; practitionerTitle: string; iconKey: string; }

export interface DoctorSummary {
  id: number; name: string; initials: string; specializationId: number; specialization: string; title: string;
  qualifications: string; yearsExperience: number; consultationFee: number; room: string | null; bio: string | null;
  isActive: boolean; nextAvailable: string | null; availableOnDate: boolean; email: string | null; invitationPending: boolean; userId: string | null;
}

export interface Slot { startAt: string; endAt: string; available: boolean; }

export type AppointmentStatus = 'Confirmed' | 'CheckedIn' | 'Completed' | 'Cancelled' | 'NoShow';
export interface Appointment {
  id: number; reference: string; status: AppointmentStatus; startAt: string; endAt: string; reason: string | null; channel: string;
  doctor: { id: number; name: string; specialization: string; title: string; fee: number };
  patient: { id: number; name: string; email: string | null; phone: string | null };
  paymentStatus: 'Paid' | 'Pending' | 'Refunded' | 'Not required'; amountPaid: number | null; paymentMethod: string | null;
  checkedInAt: string | null; cancelReason: string | null; hasMedicalRecord: boolean; canPatientChange: boolean;
  /** Online consultation (decision D17). The meeting link itself is never part of this model. */
  consultationType: ConsultationType; hasMeetingLink: boolean; joinOpensAt: string | null; joinClosesAt: string | null;
}

export type ConsultationType = 'InPerson' | 'Online';

/** GET/PUT /api/appointments/{id}/meeting-link. `url` is filled only for the doctor; the Admin always receives null. */
export interface MeetingLinkInfo { appointmentId: number; hasLink: boolean; host: string | null; updatedAt: string | null; url: string | null; }

/** POST /api/appointments/{id}/join (patient or doctor). Kept in memory only while the join dialog is open. */
export interface JoinInfo {
  appointmentId: number; url: string; provider: string; opensAt: string; closesAt: string; paymentStatus: string; notice: string;
}

export interface MedicalRecord {
  id: number; appointmentId: number; complaint: string | null; diagnosis: string | null; treatment: string | null;
  prescription: string | null; notes: string | null; followUpDate: string | null; updatedAtUtc: string; doctorName: string; appointmentAt: string;
}

export interface AppNotification { id: number; type: string; title: string; message: string; appointmentId: number | null; isRead: boolean; createdAt: string; }

export interface Patient {
  id: number; userId: string; firstName: string; lastName: string; email: string; phone: string | null; dateOfBirth: string | null;
  gender: string | null; address: string | null; emergencyContact: string | null; nic: string | null; isActive: boolean; emailConfirmed: boolean;
}

export interface Session { id?: number; dayOfWeek: number; startTime: string; endTime: string; slotMinutes: number; }
export interface Leave { id: number; startAt: string; endAt: string; reason: string | null; }
export interface OutboundMessage { id: number; channel: string; recipient: string; subject: string | null; body: string; status: string; provider: string; createdAt: string; }
