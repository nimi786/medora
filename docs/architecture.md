# Medora — Architecture

## 1. Overview

```
Browser (Angular 21 + NG-ZORRO 21)
   │  same origin: https://localhost:4200  (dev proxy forwards /api and /hubs)
   ▼
ASP.NET Core 10 Web API  (Medora.Api)
   ├─ Identity + cookie auth, role policies, antiforgery filter
   ├─ Feature endpoints (auth, doctors, appointments, payments, notifications, reports …)
   ├─ Background services (appointment reminders)
   ├─ (SignalR hub /hubs/notifications — planned; DEFERRED, notification badge polls every 30 s — decision T13)
   ├─ Adapters: SimulatedPaymentGateway, DevEmailSender, DevSmsSender (DB message log)
   └─ EF Core 10  ──►  SQL Server LocalDB 2019  (MedoraDev / MedoraTest)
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
```

## 3. Role–permission matrix (enforced by the API; the UI only hides things)

| Capability | Patient | Doctor | Receptionist |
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
| Medical records (diagnosis, treatment, notes) | Own summary (read) | Own patients (read/write) | ❌ never |
| Manage doctor accounts and info | – | Own profile | ✅ |
| Manage patient accounts | Own profile | – | ✅ |
| Manage receptionist accounts | – | – | Seeded only (no UI) |
| Reports | – | Own data | All, including payments |
| Send manual reminders | – | – | ✅ |
| View simulated message log | – | – | ✅ |

## 4. Data model (EF Core 10, SQL Server compatibility level 150)

| Table | Key columns / constraints |
|---|---|
| AspNetUsers (`AppUser`) | FirstName, LastName, IsActive, CreatedAtUtc. Roles: Patient, Doctor, Receptionist |
| Patients | UserId (unique FK), NicEncrypted, DateOfBirth, Gender, Address, EmergencyContact |
| Specializations | Name (unique), PractitionerTitle, IconKey |
| Doctors | UserId (unique FK), SpecializationId, Qualifications, YearsExperience, ConsultationFee `decimal(10,2)` (CHECK ≥ 0), Bio, Room, IsActive |
| DoctorSessions | DoctorId, DayOfWeek (CHECK 0–6), StartTime < EndTime (CHECK), SlotMinutes (CHECK in 15/30/45/60), EffectiveFrom/To. **Overlap trigger** |
| DoctorLeaves | DoctorId, StartAt < EndAt (CHECK), Reason. **Overlap trigger** |
| Appointments | Reference (unique), PatientId, DoctorId, StartAt < EndAt (CHECK, 15-minute grid), Status, Reason, Channel, BookedByUserId, RescheduledFromId, CancelReason, CheckedInAt, RowVersion |
| AppointmentTimeBlocks | (DoctorId, BlockStart) **unique** → no overlapping appointments; AppointmentId FK (cascade) |
| AppointmentStatusHistory | AppointmentId, FromStatus, ToStatus, ChangedByUserId, ChangedAtUtc, Note |
| Payments | AppointmentId, Amount, Currency = 'LKR' (CHECK), Method, Status, TransactionReference (unique), PaidAtUtc, RecordedByUserId. **Filtered unique index**: one Succeeded payment per appointment |
| MedicalRecords | AppointmentId (unique), PatientId, DoctorId, encrypted Complaint/Diagnosis/Treatment/Prescription/Notes, FollowUpDate |
| Notifications | UserId, Type, Title, Message, AppointmentId, IsRead, CreatedAtUtc |
| OutboundMessages | Channel (Email/Sms), Recipient, Subject, Body, Status, Provider = 'Simulated', CreatedAtUtc, SentAtUtc |
| AuditLogs | UserId, Action, EntityType, EntityId, AtUtc, IpAddress |

**Appointment status values:** Confirmed, CheckedIn, Completed, Cancelled, NoShow.
**Payment status values (separate from appointment status):** Pending, Succeeded, Failed, Cancelled, Refunded.

## 5. API outline (Phase 3+)

| Area | Endpoints |
|---|---|
| Health | `GET /api/health` (Phase 2: API plus database check) |
| Auth | `GET /api/auth/antiforgery`, `POST /api/auth/register`, `/login`, `/logout`, `GET /api/auth/me`, `POST /api/auth/forgot-password`, `/reset-password`, `/change-password` |
| Doctors | `GET /api/specializations`, `GET /api/doctors?q=&specializationId=&date=`, `GET /api/doctors/{id}`, `GET /api/doctors/{id}/slots?date=`, `GET/PUT /api/doctors/{id}/sessions`, `GET/POST/DELETE /api/doctors/{id}/leaves`, `POST/PUT /api/doctors` |
| Appointments | `GET/POST /api/appointments`, `GET /api/appointments/{id}`, `POST /api/appointments/{id}/reschedule`, `/cancel`, `/check-in`, `/complete`, `/no-show` |
| Patients | `GET/PUT /api/patients/me`, `GET/POST/PUT /api/patients`, `GET/POST /api/patients/{id}/medical-records` |
| Payments | `POST /api/appointments/{id}/payments` (start simulated), `POST /api/payments/{ref}/complete`, `POST /api/appointments/{id}/payments/cash` |
| Notifications | `GET /api/notifications`, `POST /api/notifications/{id}/read`, `POST /api/notifications/read-all`, `POST /api/appointments/{id}/reminders`, `GET /api/messages` (simulated log) |
| Dashboards | `GET /api/dashboard/patient`, `/doctor`, `/reception` |
| Reports | `GET /api/reports/{appointments,schedules,patient-activity,statuses,payments}?from=&to=&format=csv` |
| Users | `GET /api/users`, `POST /api/users/{id}/activate`, `/deactivate` |
| Real time | SignalR hub `/hubs/notifications` |

All errors are returned as RFC 7807 `ProblemDetails`. A slot conflict returns **409**.

## 6. Security design
- **Passwords:** Identity PBKDF2 (V3 hasher). Policy: at least 8 characters, with upper case, lower case and a digit. Lockout after 5 failures for 15 minutes.
- **Cookie:** `Medora.Auth`, HttpOnly, Secure, SameSite=Strict. Sliding expiry of 8 hours; Remember me makes it persistent for 14 days. The API returns 401/403 instead of redirecting.
- **Antiforgery:** `GET /api/auth/antiforgery` issues the readable `XSRF-TOKEN` cookie. A global filter validates `X-XSRF-TOKEN` on every unsafe method (POST/PUT/PATCH/DELETE).
- **Deactivation:** `IsActive=false` plus an updated security stamp. Cookie validation runs every minute, so existing sessions end.
- **Data Protection:** key ring in `%LOCALAPPDATA%\Medora\keys`; application name `Medora`. Encrypted columns use an EF value converter.
- **Audit:** every read of a medical record is logged in `AuditLogs`.
