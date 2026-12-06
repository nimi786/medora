# Medora — Final Demonstration Guide (8 December 2026)

Everything shown uses **fictional** people and data. Email, SMS and card payments are **simulated**, and the screens
say so. Online consultations use **external Zoom meeting links**: the doctor hosts the meeting in their own Zoom
account and Medora stores and opens the participant link. Medora does **not** host, embed or record video, and
opening the link does **not** prove attendance.

## 1. Before the demo (15 minutes before)

Use a normal PowerShell window or the VS Code terminal (**never inside Claude Desktop**), in the repository folder.

1. If the PC received new code since the last run, apply any new migrations first (safe: it never drops data):
   ```powershell
   .\scripts\setup.ps1
   ```
2. Start Medora (API + web app; it waits until web app → API → database answer, then opens the browser):
   ```powershell
   .\scripts\start.ps1
   ```
   If it prints a warning about missing migrations, stop and run step 1.
3. Sign in as any account and open http://localhost:4200/status → **Healthy**, `MedoraDev`, compatibility level 150.
4. Prepare **three separate browser sessions** so each role stays signed in:
   - Window A — normal browser window: **Admin** (later the patient for the online demo, see §3 step 9).
   - Window B — private/InPrivate window: **Doctor** `kasun.fernando@medora.example`.
   - Window C — a different browser (or browser profile): **Patient** `nimal.raj@medora.example`.
5. **Zoom (for the real online consultation):** in the presenting doctor's own Zoom account, schedule a meeting that
   starts about 10–15 minutes after the planned moment of step 9, and copy its **participant invitation link**
   (`https://…zoom.us/j/…`). Never use the host "start" link, the host key or the password on its own.
6. Afterwards: `.\scripts\stop.ps1`.

### Demo password
All seeded demo accounts share one password, stored **outside Git** in .NET user-secrets on this PC. To see it:
```powershell
dotnet user-secrets list --project backend/Medora.Api
```
Changing the secret later does not change accounts that already exist; use "Forgot Password" for that.

## 2. Demo accounts (fictional; `@medora.example` is a reserved, non-deliverable domain)

| Role | Email | Notes |
|---|---|---|
| Admin | `reception@medora.example` (email kept from the former Receptionist account on purpose) | Dilani Jayasinghe |
| Doctor | `kasun.fernando@medora.example` | General Medicine, LKR 2,500 |
| Doctor | `shalini.perera@medora.example` | Cardiology, LKR 3,500 |
| Doctor | `arjun.kumar@medora.example` | Dermatology, LKR 3,000 |
| Doctor | `nadeesha.wijesinghe@medora.example` | Pediatrics, LKR 2,800 |
| Patient | `nimal.raj@medora.example` | Has a completed visit with notes and upcoming appointments |
| Patient | `amaya.silva@medora.example` | Has an upcoming dermatology appointment |

Doctor sessions: weekdays 09:00–12:00 and 14:00–16:00 (Saturday mornings too), 30-minute slots, Asia/Colombo time.
Seeded appointments are created relative to "today", so they are always current. No online appointment is seeded:
it is booked live in the demo.

## 3. Demonstration sequence (≈ 25 minutes)

| # | Topic | Who / where | Steps | What it proves |
|---|---|---|---|---|
| 1 | **Landing page** | Signed out | Open http://localhost:4200 → navigation, hero, **Our Healthcare Services**, **Book an Appointment in Three Steps**, **Online Video Consultation** with **Book Online Consultation**, About, footer. Resize to mobile width → ☰ menu | Public landing page (D14), responsive layout, existing design tokens |
| 2 | **Patient registration and login** | New patient (any window, signed out) | **Register** → fill the form → "Check your email" → **Open development mailbox** → **Verify my email address** → **Sign In**. Optional: sign in before verifying → "Please verify your email address…" | Server-assigned Patient role, Identity confirmation token, simulated email, confirmed email required |
| 3 | **In-person booking** | Patient (window C) | **Find Doctors** → filter by specialization or date → **Book Appointment** → consultation type **In-Person Visit** (default) → date and time → **Confirm Appointment** → **Pay now (simulated)** | Live slots, MED reference, simulated LKR payment with no card fields |
| 4 | **Double-booking protection** | Patient + Admin | Admin opens the same doctor and selects the same time; confirm as the patient first, then as the Admin → "no longer available"; the slot list refreshes | Unique time-block indexes + serializable transaction |
| 5 | **Online consultation booking** | Patient (window C), or from the landing page | Landing **Book Online Consultation** (signed out → Login → doctor search with Online preselected) → choose a doctor → **Online Video Consultation** → a slot → confirm. The confirmation explains how joining works. My Appointments: **Online** badge, "Waiting for the meeting link", "Join opens …" | Online booking (FR-70), honest explanation, payment may stay pending |
| 6 | **Admin dashboard and doctor management** | Admin (window A) | **Dashboard**: today's counts, online count, "without a meeting link"; Type column; **Record payment** and **Check in** for an in-person visit (no Check in for online). **Doctors**: list, schedule, leave | Admin role (D15, formerly Receptionist), check-in rules |
| 7 | **Doctor invitation and activation** | Admin → new private window | **Doctors → Add doctor** (no password field) → **Create account and send invitation** → dev mailbox → **Accept invitation and set password** → set it once → sign in as the new doctor. Optional: **Resend invite** first → the older link is rejected | Doctor sets their own password once; single-use, expiring invitation; resend cancels earlier links (D16, D19) |
| 8 | **Doctor dashboard** | Doctor (window B) | **Dashboard**: today's appointments, Type column, online count, link status → **Appointments** | Doctor portal, own data only |
| 9 | **Zoom meeting-link management** | Doctor (window B), then Admin | To have the join window open during the demo, book (step 5) a slot starting within the next ~15 minutes. Doctor opens the online appointment → **Online consultation** panel → paste a non-Zoom URL → rejected → paste the real participant link → **Save link** → "Link added". Admin → Appointments → **Replace link**: the dialog never shows the saved link, and the Admin has no Join | Strict Zoom URL validation, encrypted storage, Admin cannot read the link |
| 10 | **Real online consultation** | Patient (window C) + Doctor (window B) | Doctor starts the meeting in Zoom as host. Patient: My Appointments → "Meeting link ready" → **Join Online Consultation** → **Open Zoom meeting in a new tab**. Doctor: **Join Online Consultation** on the Consultation page. Both meet in Zoom | Join only for the patient and assigned doctor, only inside the window (15 min before start to 30 min after end); external meeting-link integration |
| 11 | **Consultation completion** | Doctor (window B) | Write notes → **Save notes** → **Complete appointment**. Patient: status **Completed**, no Join any more; **Consultation summary**; **Notifications** | Encrypted medical records, link deleted on completion, notifications |
| 12 | **Reports** | Admin, then Doctor | **Reports** → date range → **Online Consultations** figure and **Consultation type** section → **Download CSV** (contains the type, never the link). Doctor sees only their own data; payments are Admin-only | Database-driven reports and CSV |
| 13 | **Authorization** (optional) | Patient | Open `/admin/dashboard` → redirected to the patient dashboard. Admin never sees consultation notes | Role checks on the server; the UI only hides |
| 14 | **Database and backend** | Presenter | Show `/status`; explain the architecture (§4) | |
| 15 | **Installation and startup** | Presenter | Show `scripts/setup.ps1`, `start.ps1`, `stop.ps1` and `docs/team-setup-guide.md` (§5) | Reproducible local installation |

Check-in works only **on the appointment day** and only for in-person visits; for step 6 use an in-person booking for
later today.

## 4. Talking points: database and backend
- **Stack:** Angular 21 + TypeScript + SCSS + NG-ZORRO 21 (frontend); ASP.NET Core 10 Web API, EF Core 10 and ASP.NET
  Core Identity (backend); SQL Server LocalDB 2019, compatibility level 150; xUnit integration tests against a real
  `MedoraTest` database and Vitest unit tests.
- **Three roles only:** Patient, Doctor, Admin. Admin is the former Receptionist role, renamed in place by a migration
  (same role ID, same permissions, no superuser rights, never sees medical notes).
- **Double booking:** each appointment owns 15-minute time blocks with a unique index per doctor and per patient, so
  SQL Server itself rejects overlaps, also for online consultations.
- **Security:** HttpOnly + Secure + SameSite=Strict cookie; antiforgery on every POST/PUT/DELETE; lockout; security stamp
  validated on every request; NIC, medical notes and meeting links encrypted with ASP.NET Data Protection (keys outside
  the repository); medical-record and meeting-link access audited; `Cache-Control: no-store` on API responses.
- **Online consultation (external Zoom links):** no Zoom API, SDK, credentials or paid service. The link is validated
  (HTTPS, Zoom hosts only, normal join path), encrypted, never placed in lists, notifications, emails, reports, CSV or
  logs, and deleted when the consultation is completed, cancelled or marked no-show.
- **Notifications and reminders:** in-app notifications plus simulated email/SMS. Automatic reminders 24 h and 2 h
  before; for online consultations they explain how to join and never contain the link. A rescheduled online
  consultation asks the doctor to move the Zoom meeting.
- **Honest simulation:** email/SMS go to a database log (one-time tokens are never stored there) and a development
  mailbox that exists only in Development on localhost. Payments use a clearly labelled simulated gateway.
- **Medical privacy:** a doctor's private notes are returned only to the doctor who wrote them; another doctor of the
  same patient sees the clinical summary only; the patient sees the summary; the Admin sees nothing (D21).
- **Automated tests (final, run by the team on 6 Dec 2026):** 75 / 75 backend integration tests against real SQL
  Server and 65 / 65 frontend unit tests passed, **140 / 140** in total. See
  `docs/progress-tracker.md` for the latest counts.

## 5. Talking points: local installation
- Prerequisites: Git, .NET 10 SDK, Node.js 24 LTS, SQL Server 2019 Express LocalDB. No administrator rights, no global
  Angular CLI.
- `setup.ps1` checks the software, starts LocalDB, restores packages, asks for a demo password (user-secrets, outside
  Git) and applies all EF Core migrations to `MedoraDev` (never drops data). `start.ps1` starts both servers and waits
  for the health check; `stop.ps1` stops only Medora's own processes.
- Encryption keys are created on the first start in `%LOCALAPPDATA%\Medora\keys` and must never be shared or committed.

## 6. Known limitations to state honestly
- External Zoom links only: no embedded video, no automatic meeting creation, no attendance tracking.
- No real-time push (SignalR deferred); notifications refresh every 30 seconds.
- Email, SMS and payments are simulated. No two-factor authentication.
- Local development deployment only (LocalDB, untrusted development HTTPS certificate).
