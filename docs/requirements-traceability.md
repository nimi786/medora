# Requirements Traceability Matrix — Medora

**Sources**
- **R** = `docs/Medora project progress report.pdf` (section / page).
- **S** = `docs/medora.pptx` (slide number).
- **D** = `design-reference/*.dc.html`.
- **B** = the team's brief or approved decisions (`docs/decisions.md`). These are **not** in the original client documents.

**Evidence keys**
- **IT** = backend integration test (SQL Server MedoraTest), named in `backend/Medora.Tests`.
- **UT** = Angular unit test.
- **E2E** = browser walkthrough on 2 Dec 2026 (see `progress-tracker.md`).

**Status values:** ✅ Verified · 🟡 Partially met · ⏳ Not done. Status as of **6 Dec 2026** (final: backend 75 / 75, frontend 65 / 65; source code frozen).

## Patient
| ID | Requirement | Source | Acceptance criteria | Status / evidence |
|---|---|---|---|---|
| FR-01 | Register | R§6 p7–8, S6, S8, D-Main | Unique email, password policy, hashed password, Patient role assigned server-side only | ✅ IT `Patient_registers…`, `Registration_ignores_any_role…`; E2E |
| FR-02 | Login / logout (all roles) | R§6, D-Main | Role dashboard, generic error, lockout, logout ends session | ✅ IT `Account_locks…`, cookie test; UT login; E2E (3 roles) |
| FR-03 | Remember me | D-Main | Persistent cookie only when ticked | ✅ IT `Auth_cookie_is_httponly…` (expires only with Remember me) |
| FR-04 | Forgot / reset password | D-Main | Single-use, expiring token; simulated email; no token exposure | ✅ IT `Forgot_and_reset…` (reuse rejected), `Message_log_never_contains_tokens` |
| FR-04b | **Email verification** (approved enhancement, B) | B (2 Dec decision) | Confirm before login; resend with throttling; expiry | ✅ IT `Patient_registers…`, `Tampered…`, `Verification_token_expires`, `Resend…throttled`; E2E |
| FR-05 | Patient profile management | S6 | Edit own details; NIC encrypted | ✅ UI + API `/api/patients/me`; NIC encryption IT |
| FR-06 | Patient dashboard | D-Dashboard | Counts and next appointment from the DB | ✅ E2E |
| FR-07 | Search doctors | R§1, §5, §6, D-FindDoctors | Name/specialization search | ✅ IT workflow (search); E2E |
| FR-08 | Filter by specialization and date | D-FindDoctors | Only doctors with free slots | ✅ API `date` filter; E2E |
| FR-09 | Doctor profile and availability | R§1, §5 | Qualifications, fee, next slot | ✅ Profile modal; E2E |
| FR-10 | Date/slot selection | D-Book | Booked/past slots disabled; Colombo time | ✅ IT (slot unavailable after booking); E2E (struck-through) |
| FR-11 | Book and confirm | R§6, S6, D-Book | Reference; notification; overlap rejected under concurrency | ✅ IT `Complete_…workflow`, `Concurrent_overlapping…`; E2E 409 |
| FR-12 | Reschedule | R§6, S5 | Atomic move; cut-off; notification | ✅ IT `Patient_cancel_and_reschedule…` (old slot freed) |
| FR-13 | Cancel | R§6, S5 | Slot freed; cut-off; simulated refund | ✅ IT (refund, cut-off, reception override) |
| FR-14 | Pay consultation fee (LKR, simulated) | R§6, D-Book | Success/decline; no duplicate; no card data | ✅ IT (402 decline, 409 duplicate); payment dialog has no card fields |
| FR-15 | Appointment history | D nav | Upcoming / history | ✅ E2E |
| FR-16 | In-app notifications and reminders | R§1, §5, §6 | Unread badge; reminders 24 h / 2 h | ✅ IT `Reminder_service_sends_each_reminder_once`; E2E notifications |
| FR-17 | Email/SMS reminders (simulated) | S8 | Logged, labelled | ✅ Message log (receptionist); IT |

## Doctor
| ID | Requirement | Source | Acceptance criteria | Status / evidence |
|---|---|---|---|---|
| FR-20 | Doctor dashboard | S8 | Today's list and counts | ✅ E2E |
| FR-21 | View/manage schedule | R§6 | Own appointments by day | ✅ Appointments page; E2E |
| FR-22 | Availability and leave | S8 | Overlaps rejected | ✅ IT `Doctor_manages_own_schedule…`, trigger tests |
| FR-23 | Assigned appointments only | S8 | Ownership enforced by API | ✅ IT (other doctor's sessions 403) |
| FR-24 | Authorized patient info | S8, R§6 | Own patients only; audited | ✅ IT (unrelated patient 403); audit rows (E2E DB check) |
| FR-25 | Diagnoses, treatments, notes | R§6 | Encrypted; Admin (formerly Receptionist) denied; private notes hidden from the patient and from other doctors (D21) | ✅ IT; ciphertext checked in MedoraDev; D21 IT `Two_doctors_sharing_a_patient_never_see_each_others_private_notes` (passed; `dotnet test` 75 / 75, user, 6 Dec) |
| FR-26 | Participate in reports | R§6 | Own data only | ✅ IT (doctor report has no payments); E2E |
| FR-27 | "System management" (interpreted) | R§6, S8 | Own profile, schedule, availability | ✅ Profile + schedule pages |

## Admin (formerly Receptionist — renamed 5 Dec 2026, decision D15; same requirements and permissions)
| ID | Requirement | Source | Acceptance criteria | Status / evidence |
|---|---|---|---|---|
| FR-30 | Manage bookings | R§6 | Filter, edit any appointment | ✅ Appointments page; E2E |
| FR-31 | Book on behalf of a patient | R p8 / S9 | Same rules; channel recorded | ✅ IT `Receptionist_books_for_a_walk_in…` |
| FR-32 | Reschedule/cancel any | R p8 / S9 | With reason; refund | ✅ IT |
| FR-33 | Coordinate doctor schedules | R§6 | Edit any doctor's sessions/leave | ✅ `/reception/doctors/:id/schedule` |
| FR-34 | Manage doctor information | R§10.3, S6 | Create (invitation), edit, deactivate | ✅ IT `Doctor_invitation…`; Phase 7: a deactivated doctor account is no longer offered to patients by profile or slots (IT `Deactivated_doctor_accounts_are_not_offered_to_patients_for_booking`; passed with the D21 test; `dotnet test` 75 / 75, user, 6 Dec) |
| FR-35 | Manage patient information | R§1, §5 | Walk-in registration, edit, deactivate | ✅ IT (walk-in, NIC encrypted) |
| FR-36 | Daily activities, status management | R§1, §4 | Today board; status history | ✅ E2E |
| FR-37 | Patient check-in | S8 | Same-day check-in; doctor notified | ✅ IT; E2E |
| FR-38 | Send reminders | R§6 | Manual + automatic | ✅ "Remind" action; reminder service IT |
| FR-39 | Reports | R§5, §6 | All reports, CSV | ✅ IT; E2E |
| FR-40 | User management | R§6 | Patient & doctor accounts only; no admin role | ✅ IT `Receptionist_cannot_deactivate_receptionists…`, 3 roles asserted |

## Supervisor change requests (5 Dec 2026, source B = decisions D14–D17)
| ID | Requirement | Source | Acceptance criteria | Status / evidence |
|---|---|---|---|---|
| FR-50 | Public landing page at `/` | B-D14 | Nav bar, hero, services, booking CTA, online consultation CTA ("Book Online Consultation": signed out → Login → online doctor search; signed-in patient → doctor search with online preselected; follows the server switch via `GET /api/clinic/features`), about, Sign In / Register, footer; responsive at 375/768/1024+ px; existing tokens only; "Back to Home" on auth pages; guards and protected routes unchanged | ✅ Phase 1 implemented and checked in the browser by the user. Phase 6 (5 Dec): online CTA enabled publicly, "Coming soon" and the dev preview removed; UT `landing.spec.ts` (enabled state, server switch on/off/unreachable), `login.spec.ts` (returns to `/patient/doctors?type=online`) |
| FR-41 | Receptionist renamed to Admin | B-D15 | Exactly three roles; same permissions; no medical notes; accounts, passwords and records kept; sessions still valid after migration | ✅ Phase 2 implemented: migration `RenameReceptionistRoleToAdmin` (in-place rename of role `…0003`); backend build 0 warnings; new IT `Receptionist_role_is_renamed_to_Admin_in_place…`, `Existing_sessions_take_their_role_from_the_database…`; UT `app.routes.spec.ts` (old URL redirects, guards, three menus). ✅ Verified 5 Dec: migration applied, browser check and `dotnet test` 42 / 42 by the user |
| FR-42 | Doctor sets password once | B-D16 | Admin creates the doctor without a password; one invitation; doctor sets password once; token expiry and single use kept; unactivated doctors cannot sign in; existing doctors can still sign in | ✅ Phase 3 implemented (no migration). IT `Doctor_invitation_sets_first_password_once`, `Admin_creates_doctor_without_any_password…`, `Duplicate_doctor_invitations_are_rejected…`, `Only_admins_can_create_doctor_accounts`, `Tampered_invitation_token_is_rejected…`, `Expired_invitation_token_is_rejected`, `Resent_invitation_activates_a_pending_doctor…` (Phase 6: the earlier link is rejected after a resend, D19), `Existing_doctors_keep_signing_in…`, `Invitation_tokens_only_work_for_doctor_accounts`, `Activated_doctor_can_use_forgot_and_reset_password`; UT `set-password.spec.ts`, `admin-doctors.spec.ts`. ✅ Verified 5 Dec: browser workflow and `dotnet test` 42 / 42 by the user |
| FR-70 | Online consultation (external Zoom link) | B-D17 | InPerson/Online type; existing appointments InPerson; link managed by assigned doctor or Admin; encrypted; HTTPS + Zoom hosts only; join window; not in lists/logs/CSV/notifications; no check-in for online; payment workflow and double-booking protection unchanged; real Zoom test with fictional data | 🟡 Phase 4 (backend + database) implemented: migration `AddOnlineConsultation`; IT `OnlineConsultationTests` (types and double booking, switch-off, link validation, who may manage/read/join, encryption at rest, join window with pending payment, no check-in, completion with notes, link deleted on cancel/complete, no leaks in lists/dashboards/reports/CSV/notifications/messages, model matches migration). Verified 5 Dec by the user: migration applied, `dotnet test` **71 / 71**. 🟡 Phase 5 UI implemented (5 Dec): booking type selector, type badges, patient/doctor Join (new tab, noopener/noreferrer, link never stored in the browser), doctor/Admin link management (Admin never sees the link, no Join), no check-in for online, online counts in dashboards and Reports; UT `consultation.spec`, `book-appointment.spec`, `my-appointments.spec`, `doctor-online.spec`, `admin-online.spec`, `landing.spec` (Vitest 58 / 58). ✅ Verified 5 Dec by the user: `dotnet test` **71 / 71**, manual checklist and a real two-browser Zoom meeting. Phase 6 (5 Dec): public `GET /api/clinic/features` (IT `Public_clinic_features_report_the_online_switch_without_sign_in`), booking page shows the switch up front, stale Join/link errors cleared (UT in `consultation.spec`), reschedule asks the doctor to move the Zoom meeting (IT `Rescheduling_an_online_consultation_keeps_the_link…`), cancelled appointments return no link and refuse a new one (IT extended). External meeting-link integration only, no embedded video. Vitest **65 / 65**. ✅ Verified 5 Dec by the user: `dotnet test` **73 / 73**, landing "Book Online Consultation", main manual checklist. Phase 7: security review by code (see `progress-tracker.md`), no change needed in the online-consultation code. ✅ Final: `dotnet test` **75 / 75** (user, 6 Dec) |

## Reports
| ID | Report | Status / evidence |
|---|---|---|
| RP-1 | Appointments (date/doctor/status + CSV with formula-injection protection) | ✅ |
| RP-2 | Doctors and schedules | ✅ |
| RP-3 | Patient activity | ✅ |
| RP-4 | Status summary | ✅ |
| RP-5 | Payments (receptionist only) | ✅ IT asserts doctors get no payment data |

## Non-functional
| ID | Requirement | Source | Status / evidence |
|---|---|---|---|
| NFR-01 | User-friendly, matches design | R§3, S5, S7, D-* | ✅ Design tokens and layouts verified in browser; duplicated sections removed |
| NFR-02 | Page load < 3 s | S7 | ✅ 2.0 s worst case (uncompressed dev-served production build, local), conditions in the progress tracker; Lighthouse not run |
| NFR-03 | Strong authentication/authorization | S7 | ✅ ITs incl. 401/403, antiforgery, lockout, deactivation, invitation expiry/single use/resend, meeting-link access (backend suite 73 / 73, user, 5 Dec). Phase 7 code review of every endpoint: see `progress-tracker.md` |
| NFR-04 | Encryption of user data | S7, B-D9 | ✅ PBKDF2 hashing; NIC/clinical text encrypted (ciphertext verified); keys outside repo |
| NFR-05 | Data integrity | S7 | ✅ Constraints, triggers, unique/filtered indexes, transactions |
| NFR-06 | Responsive | S11, S14 | ✅ 375/768/1024 px checks; drawer |
| NFR-07 | No double booking | R§3, §5 | ✅ Concurrency IT + browser 409 |
| NFR-08 | Real-time updates (SignalR) | R§7.1 | 🟡 Polling every 30 s instead of SignalR push — **deferred** |
| NFR-09 | Maintainability | R§7.2 | ✅ Feature folders, docs, tests |
| NFR-10 | Security hardening | S15 | ✅ Audit log, rate limiting (IT), security headers, CSV injection guard |
| NFR-11 | Asia/Colombo time | B | ✅ All clinic times +05:30 (health IT, UI) |
| NFR-12 | Error handling and validation | B | ✅ ProblemDetails, DataAnnotations validation, friendly UI messages |
| NFR-13 | Offline-capable visuals | B | ✅ 0 external requests |
| NFR-14 | Portable team setup (any member's Windows PC, no admin, no secrets in Git) | B (3 Dec handover) | 🟡 Scripts verified by the user from VS Code (setup -RunTests: 31/31 + 13/13; start/stop; status Healthy); clean-copy build verified; fresh install on the teammates' PCs still pending (`team-setup-guide.md` §9) |

> 10 Dec 2026 (D24): API documentation added (Development-only Swagger UI and OpenAPI document, plus `docs/MEDORA_API_DOCUMENTATION.md`). It is a documentation aid only; no requirement status in this file changed.
