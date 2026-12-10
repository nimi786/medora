# Medora — Architecture

## 1. Overview

```
Browser (Angular 21 + NG-ZORRO 21)
   │  same origin: http://localhost:4200  (dev proxy forwards /api to https://localhost:7149)
   ▼
ASP.NET Core 10 Web API  (Medora.Api)
   ├─ Identity + cookie auth, role policies, antiforgery filter
   ├─ Feature endpoints (auth, doctors, patients, appointments, simulated payments, online consultation,
   │                     notifications, dashboards, reports)
   ├─ Background service: appointment reminders (24 h and 2 h before)
   ├─ (SignalR real-time push — DEFERRED, not implemented; notification badge polls every 30 s — decision T13)
   ├─ Adapters: simulated payments, SimulatedEmailSender, SimulatedSmsSender (DB message log)
   └─ EF Core 10  ──►  SQL Server LocalDB 2019  (MedoraDev / MedoraTest)

External (outside Medora): Zoom. The doctor creates the meeting in their own Zoom account; Medora only stores the
participant invitation link (encrypted) and opens it in a new browser tab. No Zoom API, SDK or credentials.
```

Why one origin? The Angular dev server proxies `/api` to the backend, so the browser only talks to one site.
That lets us use strict `SameSite` cookies, avoids CORS, and lets Angular's XSRF support work unchanged.

## 2. Repository layout

```
Medora/
  CLAUDE.md, README.md, .gitignore
  docs/                   original PDF/PPTX (read-only) + project documentation
  design-reference/       original Claude Design export (read-only)
  backend/
    Medora.slnx
    Medora.Api/           Web API: Domain/, Data/, Features/, Infrastructure/
    Medora.Tests/         xUnit integration tests (SQL Server MedoraTest)
  frontend/               Angular app: src/app/{core,layout,shared,features}, src/styles
                          features/: public (landing page), auth, patient, doctor, admin, shared, system
```

## 3. Role–permission matrix (enforced by the API; the UI only hides things)

Exactly three roles. **Admin is the former Receptionist role** (decision D15, 5 Dec 2026), renamed in place with the
same role ID and exactly the same permissions. It is not a superuser: it never reads medical notes and cannot manage
other Admin accounts.

| Capability | Patient | Doctor | Admin (formerly Receptionist) |
|---|---|---|---|
| Register self (always gets the Patient role) | ✅ | – | – |
| Search doctors / view slots | ✅ | ✅ | ✅ |
| Book / reschedule / cancel | Own (2 h cut-off) | – | Any (with reason) |
| Pay online (simulated) | Own | – | – |
| Record cash payment | – | – | ✅ |
| Check-in patient | – | – | ✅ |
| Complete / mark no-show | – | Own appointments | ✅ |
| Manage sessions and leave | – | Own | Any doctor |
| View patient non-clinical profile | Own | Own patients | ✅ |
| Medical records (diagnosis, treatment, notes) | Own summary (read, never private notes) | Own consultations (read/write, incl. private notes); other visits of own patients: summary only (D21) | ❌ never |
| Manage doctor accounts and info | – | Own profile | ✅ |
| Manage patient accounts | Own profile | – | ✅ |
| Manage Admin accounts | – | – | Seeded only (no UI); an Admin cannot deactivate another Admin |
| Reports | – | Own data | All, including payments |
| Send manual reminders | – | – | ✅ |
| View simulated message log | – | – | ✅ |
| Book an online consultation (external Zoom link, D17) | Own | – | For a patient |
| Add / change / remove the Zoom meeting link | – | Own appointments | ✅ (cannot read the link back) |
| Read the meeting link | Only by joining, during the join window | Own appointments | ❌ never |
| Join an online consultation | Own, during the join window (payment may be pending) | Own, during the join window | ❌ never |

## 4. Data model (EF Core 10, SQL Server compatibility level 150)

| Table | Key columns / constraints |
|---|---|
| AspNetUsers (`AppUser`) | FirstName, LastName, IsActive, CreatedAtUtc. Roles: Patient, Doctor, Admin (fixed role IDs `…0001`–`…0003`; `…0003` was named Receptionist until migration `RenameReceptionistRoleToAdmin`) |
| Patients | UserId (unique FK), NicEncrypted, DateOfBirth, Gender, Address, EmergencyContact |
| Specializations | Name (unique), PractitionerTitle, IconKey |
| Doctors | UserId (unique FK), SpecializationId, Qualifications, YearsExperience, ConsultationFee `decimal(10,2)` (CHECK ≥ 0), Bio, Room, IsActive |
| DoctorSessions | DoctorId, DayOfWeek (CHECK 0–6), StartTime < EndTime (CHECK), SlotMinutes (CHECK in 15/30/45/60), EffectiveFrom/To. **Overlap trigger** |
| DoctorLeaves | DoctorId, StartAt < EndAt (CHECK), Reason. **Overlap trigger** |
| Appointments | Reference (unique), PatientId, DoctorId, StartAt < EndAt (CHECK, 15-minute grid), Status, Reason, Channel (`Online` or `Reception` = booked at the clinic desk by an Admin; stored value kept), BookedByUserId, RescheduledFromId, CancelReason, CheckedInAt, RowVersion, **ConsultationType** (InPerson/Online, CHECK; default InPerson for existing rows), **MeetingLinkUpdatedAtUtc** (metadata only). CHECK CK_Appointments_OnlineNoCheckIn: online consultations are never checked in |
| AppointmentMeetingLinks | AppointmentId (PK and FK, cascade), **encrypted** Url (Data Protection), UpdatedAtUtc, UpdatedByUserId. One external Zoom link per online appointment; never loaded by list/report queries; deleted when the appointment is completed, cancelled or marked no-show (D17) |
| AppointmentTimeBlocks | (DoctorId, BlockStart) **unique** → no overlapping appointments; AppointmentId FK (cascade) |
| AppointmentStatusHistory | AppointmentId, FromStatus, ToStatus, ChangedByUserId, ChangedAtUtc, Note |
| Payments | AppointmentId, Amount, Currency = 'LKR' (CHECK), Method, Status, TransactionReference (unique), PaidAtUtc, RecordedByUserId. **Filtered unique index**: one Succeeded payment per appointment |
| MedicalRecords | AppointmentId (unique), PatientId, DoctorId, encrypted Complaint/Diagnosis/Treatment/Prescription/Notes, FollowUpDate |
| Notifications | UserId, Type, Title, Message, AppointmentId, IsRead, CreatedAtUtc |
| OutboundMessages | Channel (Email/Sms), Recipient, Subject, Body, Status, Provider = 'Simulated', CreatedAtUtc, SentAtUtc |
| AuditLogs | UserId, Action, EntityType, EntityId, AtUtc, IpAddress |

**Appointment status values:** Confirmed, CheckedIn, Completed, Cancelled, NoShow.
**Payment status values (separate from appointment status):** Pending, Succeeded, Failed, Cancelled, Refunded.

## 5. API (as implemented, final — Phase 8 review of the endpoint mappings)

Every endpoint requires a signed-in user unless marked **anonymous** (fallback authorization policy). Role checks are
endpoint policies; resource ownership (own appointments / own patients) is checked inside the handler.

| Area | Endpoints |
|---|---|
| Health and features | `GET /api/health` (anonymous; API + database, `Degraded` when migrations are pending); `GET /api/clinic/features` (anonymous, read-only: online-consultation switch and join-window minutes, no personal data) |
| Auth | `GET /api/auth/antiforgery`; anonymous and rate-limited: `POST /api/auth/register`, `/confirm-email`, `/resend-verification`, `/login`, `/forgot-password`, `/reset-password`, `/accept-invitation`; `POST /api/auth/logout`; signed in: `GET /api/auth/me`, `POST /api/auth/change-password` |
| Doctors | `GET /api/specializations`; `GET /api/doctors?q=&specializationId=&date=` (Admin may add `includeInactive=true`); `GET /api/doctors/me` (Doctor); `GET /api/doctors/{id}`; `GET /api/doctors/{id}/slots?date=`; `GET /api/doctors/{id}/sessions`; `PUT /api/doctors/{id}/sessions`, `GET/POST /api/doctors/{id}/leaves`, `DELETE /api/doctors/{id}/leaves/{leaveId}`, `PUT /api/doctors/{id}` (own doctor or Admin); `POST /api/doctors/invitations`, `POST /api/doctors/{id}/invitations/resend` (Admin) |
| Patients | `GET/PUT /api/patients/me` (Patient); `GET /api/patients`, `GET /api/patients/{id}` (Doctor: own patients only; Admin: all); `POST /api/patients` (Admin, walk-in), `PUT /api/patients/{id}` (Admin); `GET /api/patients/{id}/history` (Doctor, own patients; other doctors' private `notes` are returned as `null`, D21) |
| Appointments | `GET /api/appointments?scope=&date=&from=&to=&doctorId=&patientId=&status=&q=` and `GET /api/appointments/{id}` (filtered to the caller); `POST /api/appointments` (Patient or Admin; `consultationType` `InPerson` default / `Online`); `POST …/{id}/cancel`, `…/reschedule` (Patient own with 2 h cut-off, or Admin); `…/check-in` (Admin, in-person only, appointment day); `…/no-show` (own Doctor or Admin); `…/complete` (Doctor, notes required); `…/reminders` (Admin); `GET …/{id}/medical-record` (Patient own summary or Doctor); `PUT …/{id}/medical-record` (Doctor) |
| Payments (simulated) | `POST /api/appointments/{id}/payments/simulated` (Patient, outcome `success`/`fail`), `POST /api/appointments/{id}/payments/cash` (Admin) |
| Online consultation (D17) | `GET/PUT/DELETE /api/appointments/{id}/meeting-link` (assigned doctor or Admin; only the doctor gets the URL back), `POST /api/appointments/{id}/join` (patient or assigned doctor, join window only). External meeting-link integration only: Medora does not create, host, embed or record Zoom video |
| Notifications | `GET /api/notifications`, `GET /api/notifications/unread-count`, `POST /api/notifications/{id}/read`, `POST /api/notifications/read-all` (own only); `GET /api/messages` (Admin: simulated email/SMS log) |
| Dashboards | `GET /api/dashboard/patient`, `/doctor`, `/admin` (was `/reception`) |
| Reports | `GET /api/reports/summary?from=&to=`, `GET /api/reports/appointments.csv?from=&to=` (Doctor: own data; Admin: all, including payments) |
| Users | `POST /api/users/{userId}/deactivate`, `/activate` (Admin; never Admin accounts or oneself) |
| Development only | `GET /api/dev/mailbox` (Development environment, `DevMailbox:Enabled`, loopback requests only); OpenAPI 3.1 document `/openapi/v1.json` and Swagger UI `/swagger` (decision D24) |

The complete reference (all 62 application endpoints, plus the development mailbox, with parameters, request and response
examples, status codes, roles and ownership rules) is in [MEDORA_API_DOCUMENTATION.md](MEDORA_API_DOCUMENTATION.md).
In Development it is also available interactively at https://localhost:7149/swagger. The OpenAPI metadata comes from
`backend/Medora.Api/Infrastructure/OpenApi/`. It only describes the endpoints; it does not change them.

There is **no SignalR hub**: real-time push was deferred (decision T13); the notification badge polls every 30 s.
(The dev proxy still forwards `/hubs`, reserved for that future hub.)
All errors are RFC 7807 `ProblemDetails`. A slot conflict returns **409**.

## 6. Security design
- **Passwords:** Identity PBKDF2 (V3 hasher). Policy: at least 8 characters, with upper case, lower case and a digit. Lockout after 5 failures for 15 minutes. Confirmed email required to sign in.
- **Cookie:** `Medora.Auth`, HttpOnly, Secure, SameSite=Strict, 8-hour sliding expiry ("Remember me" keeps it across browser restarts within that time). The API returns 401/403 instead of redirecting.
- **Antiforgery:** `GET /api/auth/antiforgery` issues the readable `XSRF-TOKEN` cookie (a fresh one after sign-in and sign-out). A global filter validates `X-XSRF-TOKEN` on every unsafe method (POST/PUT/PATCH/DELETE).
- **Session revocation:** the security stamp and `IsActive` are validated on **every request** (T14), so deactivation and password reset end existing sessions immediately.
- **Tokens:** email confirmation (24 h), password reset (1 h) and doctor invitation (72 h) are Data Protection tokens bound to the security stamp, so they are single-use; resending an invitation rotates the stamp and cancels earlier links (D19). Links appear only in the simulated email body and the loopback-only development mailbox, never in the message log.
- **Data Protection:** key ring in `%LOCALAPPDATA%\Medora\keys`; application name `Medora`. NIC, medical notes and meeting links are encrypted with an EF value converter.
- **Response headers:** `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer` on every response; the join link opens with `rel="noopener noreferrer"`.
- **Audit:** every read or write of a medical record, every patient-history view and every meeting-link read, set, update, removal and join is logged in `AuditLogs` (ids only, never the link).
- **Logging:** EF SQL command logging is at Warning; sensitive data logging is off.
