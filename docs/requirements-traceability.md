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

**Status values:** ✅ Verified · 🟡 Partially met · ⏳ Not done. Status as of **2 Dec 2026**.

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
| FR-25 | Diagnoses, treatments, notes | R§6 | Encrypted; receptionist denied; private notes hidden from patient | ✅ IT; ciphertext checked in MedoraDev |
| FR-26 | Participate in reports | R§6 | Own data only | ✅ IT (doctor report has no payments); E2E |
| FR-27 | "System management" (interpreted) | R§6, S8 | Own profile, schedule, availability | ✅ Profile + schedule pages |

## Receptionist
| ID | Requirement | Source | Acceptance criteria | Status / evidence |
|---|---|---|---|---|
| FR-30 | Manage bookings | R§6 | Filter, edit any appointment | ✅ Appointments page; E2E |
| FR-31 | Book on behalf of a patient | R p8 / S9 | Same rules; channel recorded | ✅ IT `Receptionist_books_for_a_walk_in…` |
| FR-32 | Reschedule/cancel any | R p8 / S9 | With reason; refund | ✅ IT |
| FR-33 | Coordinate doctor schedules | R§6 | Edit any doctor's sessions/leave | ✅ `/reception/doctors/:id/schedule` |
| FR-34 | Manage doctor information | R§10.3, S6 | Create (invitation), edit, deactivate | ✅ IT `Doctor_invitation…` |
| FR-35 | Manage patient information | R§1, §5 | Walk-in registration, edit, deactivate | ✅ IT (walk-in, NIC encrypted) |
| FR-36 | Daily activities, status management | R§1, §4 | Today board; status history | ✅ E2E |
| FR-37 | Patient check-in | S8 | Same-day check-in; doctor notified | ✅ IT; E2E |
| FR-38 | Send reminders | R§6 | Manual + automatic | ✅ "Remind" action; reminder service IT |
| FR-39 | Reports | R§5, §6 | All reports, CSV | ✅ IT; E2E |
| FR-40 | User management | R§6 | Patient & doctor accounts only; no admin role | ✅ IT `Receptionist_cannot_deactivate_receptionists…`, 3 roles asserted |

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
| NFR-03 | Strong authentication/authorization | S7 | ✅ 31 ITs incl. 401/403, antiforgery, lockout, deactivation |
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
