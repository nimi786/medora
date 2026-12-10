# Progress Tracker — Medora

Demo date: **8 Dec 2026**. Only verified results are marked ✅. Each "Evidence" entry is something that was actually run.

| Phase | Scope | Status (3 Dec 2026) |
|---|---|---|
| 1 | Inspection, requirements, architecture | ✅ Approved |
| 2 | Foundation | ✅ Approved and committed locally (`58b7b3d`) |
| 3 | Authentication, email verification, invitations, authorization | ✅ Implemented and verified; committed locally on 3 Dec 2026 |
| 4 | Patient portal and booking workflow | ✅ Implemented and verified; committed locally on 3 Dec 2026 |
| 5 | Doctor portal and medical records | ✅ Implemented and verified; committed locally on 3 Dec 2026 |
| 6 | Receptionist portal | ✅ Implemented and verified; committed locally on 3 Dec 2026 |
| 7 | Payments (simulated), notifications, reminders, reports | ✅ Implemented and verified; committed locally on 3 Dec 2026 |
| 8 | Integration, security and performance checks | ✅ Done — see results and open items below |
| 9 | Demo data, guide, documentation | ✅ Done — `docs/demo-guide.md` |

> On 2 Dec the user authorised continuous implementation of Phases 3–9 in one session. On 3 Dec, after independent verification, the user approved one local commit of Phases 3–9 plus the team-handover work (not pushed).

## Verification evidence (2 Dec 2026)

| Check | Result |
|---|---|
| `dotnet build backend/Medora.slnx` | ✅ 0 warnings, 0 errors |
| Backend integration tests (SQL Server **MedoraTest**) | ✅ **31 / 31 passed** (auth 15, workflow 6, schema 9, health 1); 0 leftover test rows |
| Frontend unit tests (Vitest, `--watch=false`) | ✅ **13 / 13 passed** in 4 files |
| Frontend production build | ✅ Succeeds, 0 compiler warnings; ⚠️ initial bundle 726 kB raw / ~140 kB gzip, over the 500 kB budget (budget **not** raised) |
| `has-pending-model-changes` | ✅ None — Phases 3–9 needed no schema change beyond `InitialSchema` |
| Browser end-to-end (built-in browser, MedoraDev) | ✅ Register → simulated email → verify → login → search → book today 15:30 → conflicting booking rejected (409) → receptionist cash payment → check-in → doctor notes (stored as ciphertext, audited) → complete → patient sees Completed / Paid / notifications / summary → reports (doctor-scoped) → patient gets 403 on 5 staff endpoints |
| Cookies | ✅ Only `XSRF-TOKEN` readable by JavaScript; auth cookie HttpOnly / Secure / SameSite=Strict (also asserted by a test) |
| Mobile (375 px) | ✅ Drawer navigation; booking summary visible; no horizontal overflow |
| Page load (NFR-02) | ✅ Patient dashboard content visible at **2.0 s** on a cold load, measured on `ng serve --configuration production` (**uncompressed, inline source maps — worst case**), Chrome-based app browser, local API + LocalDB, same PC. Real gzip payload ≈ 140 kB. Lighthouse was not run. |
| Original files | ✅ 11 / 11 SHA-256 unchanged (checked at end) |

## Defects found and fixed during Phases 3–9
| # | Defect | Found by | Fix |
|---|---|---|---|
| 1 | Two test-design errors (dev mailbox 401 vs 404; doctor *was* related to the walk-in patient) | Test run | Tests corrected to assert the true, secure behaviour — no app code weakened |
| 2 | Native `<select>` not styled (NG-ZORRO `nz-input` ignores selects) | Browser check | Global `select[nz-input]` style using the design's input tokens |
| 3 | Patient API response included the doctor's private notes (not shown in the UI) | Browser review | Server strips `notes` for patients; test asserts it |
| 4 | Doctor activation in reception UI called a non-existent endpoint | Code review | Doctor summary exposes `userId` to receptionists only |
| 5 | Duplicate unread-count request on shell load | Network check | Removed the redundant call |
| 6 | 14 Angular NG8113 unused-import warnings | Build | Per-component imports |

## Incident: database "missing" outside Claude Desktop (2 Dec 2026), resolved
- **Symptom:** started from VS Code, the API got `SQL error 4060: Cannot open database "MedoraDev"`, demo data wasn't seeded (no password), and the reminder service failed.
- **Root cause:** the Claude desktop app is a packaged Windows app. AppData writes from it, or from processes it starts, are redirected to `%LOCALAPPDATA%\Packages\Claude_pzs8sxrjxfjjc\LocalCache\`. The LocalDB instance list (`master.mdf`), the Data Protection key and the user-secrets ended up there. The `.mdf`/`.ldf` files in `%USERPROFILE%` were not redirected.
- **Resolution (done by the user in VS Code):** backed up the files, attached MedoraDev and MedoraTest to the real instance, and copied the key and `secrets.json` to their normal locations. No data lost; nothing dropped.
- **Prevention:** scripts refuse to run under redirection (probe-file check); documented in `team-setup-guide.md` §7 and `CLAUDE.md`.

## Team handover preparation (3 Dec 2026), local only, not committed
| Check | Result |
|---|---|
| Secret audit of tracked and untracked files and the full Git history | ✅ Demo password value: 0 occurrences in files and in history. Data Protection key XML: 0. `.mdf`/`.ldf`/`.pfx`/`.key`/`secrets.json` never committed. Only fictional test-only passwords in the test project (MedoraTest) |
| Machine-specific paths | ✅ Removed from README, CLAUDE.md and demo-guide. Remaining `localhost:7149` / `4200` are the project's fixed dev ports (launchSettings / proxy), same on every PC |
| Scripts `scripts/setup.ps1`, `start.ps1`, `stop.ps1` (+ `_common.ps1`) | ✅ Parse without errors in Windows PowerShell 5.1; ASCII-only; CRLF enforced by `.gitattributes` |
| Redirection guard | ✅ Triggered correctly inside Claude Desktop (stops with explanation; probe file cleaned up) |
| Clean-copy build (only Git-visible files copied to an empty folder) | ✅ `dotnet tool restore` OK; `dotnet build` 0 warnings / 0 errors; `npm ci` OK; production build OK (same 726 kB budget warning); Vitest 13 / 13 |
| Full scripted install on a clean PC (LocalDB, migrations, seeding, start/stop) | ⏳ **Not verified by Claude.** It can't be verified safely from inside Claude Desktop (redirection), and running the full scripts was blocked by the session's safety classifier. Manual checklist: `team-setup-guide.md` §9 |
| Backend tests after handover changes | ⏳ No backend code changed. To be re-run by the user from a normal terminal (`dotnet test backend/Medora.slnx`) |
| Original files | ✅ 11 / 11 SHA-256 unchanged |

### Focused safety review (3 Dec 2026, later)
| Item | Result |
|---|---|
| `.claude/launch.json` | ✅ Removed from the index (`git rm --cached`; local file kept) and added to `.gitignore` |
| Redirection guard fails safe | ✅ 6 cases tested in child processes (guard function only): real Claude parent → stop; probe redirected → stop; LOCALAPPDATA empty → stop; LOCALAPPDATA not the user's known folder → stop; process list unreadable → probe still stops; probe write fails → stop. **Defect found and fixed:** the first version passed when no `Packages` folder existed (fail-open). It now stops, and checks the Windows known folder the API actually uses |
| Backend tests cannot touch MedoraDev | ✅ Code review (no code change needed). Three independent layers: environment `Testing` (the only MedoraDev connection string, in `appsettings.Development.json`, isn't loaded; user-secrets and demo seeding are Development-only); explicit MedoraTest connection string via `UseSetting`; runtime guard `AssertTestDatabaseAsync` (connection string *and* live `DB_NAME()`) before `MigrateAsync` and before any test data. All 4 test classes use the guarded collection fixture; derived `WithWebHostBuilder` factories inherit the same configuration |
| Orphaned database files | ✅ `setup.ps1` now checks **MedoraDev and MedoraTest** (`.mdf` or `.ldf` present but not attached) → stops with backup and attach instructions; never attaches, deletes or overwrites |
| Node.js check | ✅ Now exactly Angular 21's `engines` range `^20.19.0 \|\| ^22.12.0 \|\| >=24.0.0` (read from the installed `@angular/core`, `cli` and `build`); odd-numbered majors warn |
| Process ownership | ✅ `start.ps1` records run id + process start time; `stop.ps1` stops a window only if id, name, run id and start time all match; port fallback only for command lines containing this repository's full path (the looser `*Medora.Api*` match was removed, so another clone is never stopped). Logic reviewed and parsed; **not executed** (no servers started from Claude) |
| Execution policy | ✅ Process-scoped option documented (`Set-ExecutionPolicy -Scope Process -ExecutionPolicy RemoteSigned`, this window only) |
| Setup while Medora running | ✅ `setup.ps1` stops if port 7149/4200 is in use (npm ci would fail on locked files) |

### Independent verification by R. Savithkumar from VS Code (3 Dec 2026, reported by the user)
| Check | Result |
|---|---|
| `.\scripts\setup.ps1 -RunTests` | ✅ Completed; backend tests **31 / 31**, frontend tests **13 / 13** |
| `.\scripts\start.ps1` / `.\scripts\stop.ps1` | ✅ Tested |
| Receptionist sign-in | ✅ |
| `/status` | ✅ Healthy; `MedoraDev`; compatibility level 150; pending migrations 0 |
| Data after restart | ✅ Existing patient and appointment records still available; consultation summary previously verified |
| Backups | ✅ Project folder and database backups made by the user |

Run outside Claude Desktop, in a normal terminal, which confirms the redirection fix and the scripts on the main development PC. A fresh install on the teammates' PCs is still to be done (`team-setup-guide.md` §9).

## Supervisor change requests — revised plan (5 Dec 2026, decisions D14–D18)

Development is **local-only** (D18): no Git or GitHub operations until the user authorizes them separately.
Each feature is completed end to end. Target: implementation 5 Dec 2026; final demonstration 8 Dec 2026.

| Phase | Scope | Status |
|---|---|---|
| 0 | Local preparation, approved rule updates (CLAUDE.md, D14–D18, FR-41/42/50/70) | ✅ Done 5 Dec |
| 1 | Public landing page (FR-50) | ✅ Implemented; build and unit tests pass; landing page checked in the browser by the user (reported 5 Dec) |
| 2 | Receptionist → Admin, frontend + backend + migration (FR-41) | ✅ Implemented and verified: Admin sign-in and pages checked in the browser by the user; backend integration tests **42 / 42 passed** (run by the user, 5 Dec) |
| 3 | Doctor account creation / password set once (FR-42) | ✅ Implemented and verified (no migration): browser workflow checked by the user; backend **42 / 42 passed** (user, VS Code); Vitest **32 / 32** |
| 4 | Online consultation backend and database (FR-70) | ✅ Implemented and verified: migration `AddOnlineConsultation` applied by the user; backend **71 / 71 passed** (user, VS Code, 5 Dec); Vitest 32 / 32; app opens, landing still shows "Coming soon" |
| 5 | Online consultation frontend and Zoom link (FR-70) | ✅ Implemented and verified: Vitest **58 / 58**; backend **71 / 71 passed** (user, VS Code, 5 Dec); the user tested the complete workflow manually, including a real external Zoom meeting |
| 6 | Final system integration | ✅ Implemented and verified: backend **73 / 73 passed** (user, VS Code, 5 Dec, 70.9 s, build succeeded); Vitest **65 / 65**; landing page shows **Book Online Consultation** without "Coming soon"; main manual checklist passed (user) |
| 7 | Final security and regression review | ✅ Approved 6 Dec: 3 small corrections, 1 new backend test, 1 test-timeout fix; backend **75 / 75 passed** (user, VS Code, 6 Dec; 0 failed, 0 skipped); Vitest **65 / 65** |
| 8 | Final documentation and demonstration readiness | ✅ Approved 6 Dec: README, CLAUDE.md, architecture, decisions, RTM, demo guide, setup guide updated; new `release-readiness.md`. Fresh install and final browser re-check **pending** |
| 8b | Final completion (6 Dec): private-notes privacy fix (D21), focused review, portability check, docs and handover | ✅ Done and verified: 1 backend fix, 1 new backend test; backend **75 / 75 passed** (user, VS Code, 6 Dec; 0 failed, 0 skipped), build succeeded (191.1 s); Vitest **65 / 65**; **140 / 140** automated tests. Source code frozen 6 Dec. **Pending:** final browser re-check, fresh install |
| 9 | GitHub upload to the official team repository https://github.com/nimi786/medora (`main`) | ✅ Authorized by the user on 6 Dec; normal fast-forward push on top of the team's existing history (no force, no history rewrite). Details: `ai-usage-log.md` and decision D22 |

### Phase 1 evidence (5 Dec 2026, run by Claude Code inside Claude Desktop; no database or API involved)
| Check | Result |
|---|---|
| Frontend unit tests (Vitest, `--watch=false`) | ✅ **21 / 21 passed** in 5 files (13 existing + 8 new in `landing.spec.ts`) |
| Frontend production build | ✅ Succeeds. Only warning: the known initial-bundle budget (726.47 kB vs 500 kB, budget **not** raised; was 726 kB). New lazy chunk `landing` 17.03 kB raw / 4.67 kB transferred. No component-style budget warning |
| `ng test` / `ng build` process exit | ⚠️ Both finished their work but did not exit (known issue); the processes were stopped after the results were printed |
| Original files | ✅ 11 / 11 SHA-256 unchanged |
| Browser check (desktop / tablet / mobile) | ⏳ Not done by Claude (the dev server is not run from Claude Desktop). To be done by the user — checklist below |

**Manual browser checklist (user, from VS Code after `.\scripts\start.ps1`):**
1. Signed out, open http://localhost:4200/ → landing page (not Login). Check nav bar, hero, Services (4 cards), Book an Appointment, Online Consultation (marked "Coming soon", no online booking), About, footer.
2. Click the nav links → the page scrolls to each section. "Sign In" → `/login`, "Register" → `/register`.
3. On Login, Register, Forgot Password and Verify Email → "← Back to Home" returns to `/`.
4. Open http://localhost:4200/some-unknown-page → back to `/`. Open http://localhost:4200/patient/dashboard while signed out → Login.
5. Sign in as a patient, open `/` → "Go to Dashboard"; "Book an Appointment" → Find Doctors. Sign in as doctor and receptionist → "Go to Dashboard" goes to their own dashboard.
6. Browser developer tools device mode at 375, 768 and 1280 px: no horizontal scrolling; on 375 px the ☰ button opens and closes the menu.

### Phase 2 evidence (5 Dec 2026, run by Claude Code inside Claude Desktop; no database touched)
| Check | Result |
|---|---|
| `dotnet build backend/Medora.slnx` (API + tests) | ✅ 0 warnings, 0 errors |
| Frontend unit tests (Vitest) | ✅ **25 / 25 passed** in 6 files (21 before + 4 new in `app.routes.spec.ts`). First run: 2 failures caused by a test-design error (TestBed configured twice in one test); fixed in the test only |
| Frontend production build | ✅ Succeeds; only the known initial-bundle budget warning (726.76 kB vs 500 kB, not raised). Lazy chunk `admin-pages` 28.88 kB |
| Backend integration tests (MedoraTest) | ✅ Not run by Claude (rule). Run by the user from VS Code on 5 Dec, after Phase 3: **42 / 42 passed**, 0 failed, 0 skipped (includes both new Phase 2 tests) |
| Migration applied to MedoraDev | ✅ Applied by the user (Admin demo account signs in as Admin; checked in the browser) |
| Line endings | ✅ All files changed today are CRLF (an LF conversion by Git Bash `sed -i` was found and reverted) |
| Original files | ✅ 11 / 11 SHA-256 unchanged |

**Migration `20261205100000_RenameReceptionistRoleToAdmin`:** changes only `Name`/`NormalizedName` of the role row
`7a1f0d3e-0000-4000-8000-000000000003` (Receptionist → Admin). Role ID, concurrency stamp, `AspNetUserRoles`, accounts,
passwords and all other rows are untouched. Safety checks stop it (nothing changed) if the row is missing or another
`Admin` role exists. `Down` reverses the rename.

**Commands for the user (normal VS Code PowerShell terminal, repository root):** see the Phase 2 report in the session;
in short: `.\scripts\stop.ps1` → back up MedoraDev → role check (before) → `has-pending-model-changes` →
`database update` → role check (after; same user counts) → `dotnet test backend/Medora.slnx` → `.\scripts\start.ps1`.

**Manual browser checklist (Phase 2):**
1. Sign in with `reception@medora.example` and the existing demo password → lands on `/admin/dashboard`; sidebar shows Dashboard, Appointments, Book Appointment, Patients, Doctors, Reports, Message Log, My Profile.
2. Old bookmarks: `/reception/dashboard`, `/reception/patients?create=1`, `/reception/doctors/1/schedule` → the matching `/admin/...` page.
3. Every Admin function still works: book for a patient, record cash payment, check in, remind, reschedule/cancel, add doctor (invitation), register walk-in, deactivate/activate patient, edit doctor schedule, reports with payments, message log.
4. Admin still cannot read consultation notes (no notes on Admin screens; `/api/appointments/{id}/medical-record` → 403).
5. Patient (`nimal.raj@…`) and doctor (`kasun.fernando@…`) sign in as before; `/admin/dashboard` sends them to their own dashboard.
6. An Admin session that was open before the migration keeps working after it (or sign out and in again).
7. Landing page `/` still shows; signed in as Admin, "Go to Dashboard" opens `/admin/dashboard`.

### Phase 3 evidence (5 Dec 2026, run by Claude Code inside Claude Desktop; no database touched)
**Root cause (honest finding):** inspection did **not** find a second password step for doctors. The Admin form already
had no password field and the API already created doctors without a password; the doctor sets it once through the
invitation link. The confusion most likely came from the activation page reusing the "Reset Password / New Password"
wording, and from the patient Register page (password + confirmation). Real weaknesses were found and fixed:
(1) accept-invitation added the password and then saved `EmailConfirmed` in a second step (a failure between them could
leave a doctor with a password but unable to sign in); (2) the role assignment result was not checked when creating a
doctor; (3) invitation tokens were accepted for any account type, not only doctors; (4) the Admin form did not validate
the invitation email and its wording did not explain the workflow. No database migration is needed.

| Check | Result |
|---|---|
| Restart recovery | ✅ The 4 files edited before the unexpected restart (`AuthEndpoints.cs`, `DirectoryEndpoints.cs`, `admin-pages.ts`, `auth-pages.ts`) were complete: CRLF intact, no null bytes, all 14 edit markers present, compile OK |
| `dotnet build backend/Medora.slnx` (API + tests) | ✅ 0 warnings, 0 errors (with the 9 new integration tests) |
| Frontend unit tests (Vitest) | ✅ **32 / 32 passed** in 8 files (25 before + 4 `set-password.spec.ts` + 3 `admin-doctors.spec.ts`). First run: 1 failure caused by the test typing an email with spaces (rejected by the validator before sending); fixed in the test only |
| Frontend production build | ✅ Succeeds; only the known initial-bundle budget warning (726.77 kB vs 500 kB, not raised) |
| Backend integration tests (MedoraTest) | ✅ Run by the user from VS Code (5 Dec): **42 / 42 passed**, 0 failed, 0 skipped; build succeeded. The SQL error lines in the test log are expected: they come from tests that prove the database rejects double bookings and off-grid times |
| Manual browser checklist | ✅ Done by the user: creation without password, invitation, activation, sign-in all work |
| Line endings / original files | ✅ All changed files CRLF; 11 / 11 SHA-256 unchanged |

**Manual browser checklist (Phase 3):**
1. Admin → Doctors → "+ Add doctor": the form has no password field; the button says "Create account and send invitation". Submit → success message names the address; the doctor shows "Invitation pending".
2. Try the same email again → "An account with this email already exists."
3. Sign in as the new doctor before activation → refused.
4. Open `/dev/mailbox` → "Accept invitation and set password" → page "Activate your doctor account" → enter the password and its confirmation once → "Activate account" → success.
5. Open the same link again and submit → rejected. Admin → the doctor now shows "Active" and no "Resend invite".
6. Sign in as the new doctor → Doctor Dashboard.
7. Forgot password for the new doctor → reset link in the dev mailbox → new password works.
8. Existing demo doctor (`kasun.fernando@…`) still signs in with the existing demo password.

### Phase 4 evidence (5 Dec 2026, run by Claude Code inside Claude Desktop; no database touched)
**Scope:** backend and database only (decision D17, Option A: external Zoom meeting links). The UI does not offer
online booking yet (Phase 5); the landing page still shows online consultation as "coming soon".

| Check | Result |
|---|---|
| `dotnet build backend/Medora.slnx` (API + tests) | ✅ 0 warnings, 0 errors. A first build had 1 nullability warning in the new mapping; fixed, not suppressed |
| Meeting-link validator (standalone copy of the class compiled in the scratchpad; no database, no API) | ✅ all 20 test URLs behave as expected (16 rejected, 4 accepted). This check found that `Uri` percent-encodes `<` in the query, so the query is now checked on the text as entered |
| Frontend unit tests (Vitest) / production build | ✅ 32 / 32; build succeeds with only the known budget warning (no frontend files changed in Phase 4) |
| Backend integration tests (MedoraTest) | ✅ Not run by Claude (rule). Run by the user from VS Code (5 Dec): **71 / 71 passed**, 0 failed, 0 skipped; build succeeded (42 earlier + 29 new: 9 facts + 20 validator cases) |
| Migration applied to MedoraDev | ✅ Applied by the user; the application opens and the landing page still shows online consultation as "Coming soon" |
| Line endings / original files | ✅ All changed files CRLF; 11 / 11 SHA-256 unchanged |

**Migration `20261205120000_AddOnlineConsultation` (hand-written, additive):** adds `Appointments.ConsultationType`
(NOT NULL, default `InPerson` → every existing appointment becomes InPerson), `Appointments.MeetingLinkUpdatedAtUtc`
(nullable), table `AppointmentMeetingLinks` (encrypted URL, cascade delete) and two CHECK constraints. Nothing is
dropped or rewritten. `Down` removes these again. A new integration test asserts `HasPendingModelChanges() == false`.

### Phase 5 evidence (5 Dec 2026, run by Claude Code inside Claude Desktop; no database, API or LocalDB started)
**Scope:** online consultation frontend on top of the verified Phase 4 API (decision D17). No new endpoint, no migration.
One small backend change: the "online booking switched off" 409 now carries `code: "online_unavailable"` so the booking
page can explain it (it never falls back to an in-person booking); the existing switch-off test now also asserts the code.

| Check | Result |
|---|---|
| Frontend unit tests (Vitest) | ✅ **58 / 58** (32 earlier + 26 new). A first run had 3 failures, all mistakes in the new tests (an input placeholder legitimately contains `zoom.us/j/…`; one text-spacing assumption); fixed in the tests only |
| Production build (`npm.cmd run build`) | ✅ Succeeds; only the known budget warning (initial 726.78 kB vs 500 kB; was 726.77 kB) |
| `dotnet build backend/Medora.slnx` | ✅ 0 warnings, 0 errors |
| Backend integration tests | Not run by Claude (rule). Expected **71 / 71** (same count; one test gained an assertion). **User to run** |
| Line endings / original files | ✅ All changed and new files CRLF; 11 / 11 SHA-256 unchanged |
| Manual browser checklist and real Zoom test | ⏳ **User** (two browser sessions, same backend and MedoraDev) |

**What the UI does:** consultation type selector in booking (in-person default; `?type=online` preselects online);
type badges in all lists; patient and doctor **Join Online Consultation** via `POST /api/appointments/{id}/join`
(the link opens from a real link click in a new tab with `noopener noreferrer`; it is kept in memory only while the
dialog is open); doctor and Admin add / replace / remove the link via `/meeting-link` (the Admin never receives or sees
it, and has no Join); no Check-in button for online appointments; online counts on the doctor and Admin dashboards and
in Reports; rescheduling notices to review the Zoom meeting time. Landing page: enabled state prepared but **not public**
(`ONLINE_CONSULTATION_AVAILABLE = false`); local preview only in development builds at `/?preview=online`.

**Verified by the user (5 Dec):** `dotnet test` **71 / 71** (0 failed, 0 skipped, build succeeded); the complete online
consultation workflow worked in the browser, including a real external Zoom meeting joined from two separate sessions.
Reported issue: the doctor's Consultation page once showed "Link added", "Meeting link ready" and "Add the Zoom meeting
link for this appointment first." together (fixed in Phase 6).

### Phase 6 evidence (5 Dec 2026, run by Claude Code inside Claude Desktop; no database, API or LocalDB started)
**Zoom integration is external meeting-link integration:** the doctor creates the meeting in their own Zoom account and
pastes the participant invitation link; Medora stores it encrypted and opens it in a new tab for the patient and the
assigned doctor during the join window. Medora does not create, host, embed or record video.

| Check | Result |
|---|---|
| Frontend unit tests (Vitest) | ✅ **65 / 65** in 13 files (58 earlier + 7 new). A first run had 1 failure in a new regression test: an old error came back when the link status flipped back. Fixed in the code (`linkedSignal`), not in the test |
| Production build | ✅ Succeeds; only the known budget warning (initial 726.77 kB vs 500 kB) |
| `dotnet build backend/Medora.slnx` | ✅ 0 warnings, 0 errors |
| Backend integration tests | Not run by Claude (rule). Expected **73 / 73** (71 + 2 new facts; 2 existing tests gained assertions). **User to run** |
| Line endings / original files | ✅ All changed and new files CRLF; 11 / 11 SHA-256 unchanged |

**Changes:**
1. Landing page: `ONLINE_CONSULTATION_AVAILABLE = true`; "Coming soon" and the `?preview=online` mechanism removed. New
   anonymous read-only `GET /api/clinic/features` (no personal data, no migration): if the clinic switches online booking
   off, the landing page says so and offers an in-person visit, and the booking page explains it before Confirm (which is
   disabled for Online). If the call fails, the button stays and the booking API still refuses with `online_unavailable`.
2. **Stale error root cause:** `JoinOnline` kept its `error` signal after a refused Join. A doctor who pressed Join
   before adding the link got `no_link` → "Add the Zoom meeting link…first"; adding the link updated the appointment
   (`hasMeetingLink = true` → "Meeting link ready") but nothing cleared the old error. Fix: the error is a `linkedSignal`
   reset whenever the appointment's id, status, start time, link availability or join state changes. The link manager's
   error is reset when the appointment or its status changes, and on every save/remove. Genuine server errors are still
   shown until something they were about changes or the next attempt.
3. Rescheduling an online consultation adds to the doctor's notification: change the meeting time in Zoom or replace
   the link (the link itself is never included).
4. Doctor invitation resend now rotates the security stamp first, so earlier invitation links stop working (D19).

**Verified by the user (5 Dec):** `dotnet test` **73 / 73** (0 failed, 0 skipped, 70.9 s, build succeeded); Vitest
65 / 65; the landing page shows **Book Online Consultation** without "Coming soon"; the main manual checklist passed.
Total automated tests passing at that point: 138.

### Phase 7 evidence: final security and regression review (5 Dec 2026, Claude Code, code review only)
**Method:** reading every endpoint mapping and handler, `Program.cs` (Identity, cookie, antiforgery, headers, logging),
the migrations, the frontend routes and guards, and the existing tests. No API, database or LocalDB was started; no
penetration test was performed. "Verified" below means *confirmed in the code and covered by the named automated
tests*, which the user ran (73 / 73).

| Area | Finding |
|---|---|
| Roles and API authorization | ✅ Exactly three roles; every endpoint has a role policy or is explicitly anonymous (fallback: signed-in user); ownership filter `VisibleTo` on every appointment query (Doctor: own, Patient: own, Admin: all); doctors see only their own patients (`/patients`, `/patients/{id}`, `/history`) |
| Passwords, activation, tokens | ✅ PBKDF2, lockout 5 / 15 min, confirmed email required; invitation single-use, expiring and (Phase 6) cancelled by a resend; reset and confirmation tokens bound to the security stamp |
| Cookie and antiforgery | ✅ HttpOnly, Secure, SameSite=Strict; antiforgery filter on every POST/PUT/PATCH/DELETE; security stamp and `IsActive` validated on every request |
| Medical notes | ✅ Admin has no route to medical records (`GetRecord` allows Patient/Doctor only; history Doctor only); patients never receive private notes |
| Double booking, scheduling | ✅ Unique 15-minute time blocks per doctor and per patient + serializable transactions (book, reschedule); session/leave overlap triggers; leave refused over confirmed appointments |
| In-person / online, payments | ✅ Check-in Admin-only, appointment day, in-person only (API + CHECK constraint); one successful payment per appointment (filtered unique index); cancellation refunds (simulated) |
| Migrations | ✅ Three migrations in order; Designer files and snapshot present; test `HasPendingModelChanges() == false` passed in the user's run. MedoraDev and MedoraTest stay separate (`appsettings.Development.json` vs the test factory's own connection string) |
| Online consultation | ✅ Strict Zoom URL validator (20 cases); link encrypted; per-appointment authorization; join window enforced on the server; Admin cannot read or join; completed/cancelled/no-show delete the link; no leaks in lists, dashboards, reports, CSV, notifications, messages or audit rows (tested); `Cache-Control: no-store` on every response; EF SQL logging at Warning |
| Hard-coded secrets / real data | ✅ None found. Test passwords and the test Zoom link are obviously fictional; demo data uses the reserved `medora.example` domain; the demo password lives in user-secrets |

**Corrections (all small, no migration, no new dependency):**
1. Patient registration and Admin walk-in patient creation did not check the result of assigning the Patient role
   (the doctor flow already did since Phase 3). Now checked; a failure rolls back the transaction.
2. A doctor whose **user account** was deactivated was hidden from search and refused by booking, but
   `GET /api/doctors/{id}` and `/slots` still answered for patients. They now apply the same rule (Admin unaffected).
   New test `Deactivated_doctor_accounts_are_not_offered_to_patients_for_booking`.
3. `start.ps1` reported "healthy" even when `/api/health` said **Degraded** (pending migrations). It now prints a clear
   warning telling the user to back up and run `setup.ps1`. (Parsed for syntax; not executed by Claude.)
4. Test reliability: in the full parallel Vitest run, the routing test "keeps the protected application behind the
   sign-in guard" exceeded Vitest's 5 s default (5.4 s; it lazy-loads real page chunks). Run alone the whole file
   passed 11 / 11 in 1.7 s. The two real-router tests now have an explicit 15 s timeout; no assertion changed.

**Observations reported, not changed (team decision):**
- ~~A doctor viewing a shared patient's history also sees other doctors' private notes~~ - **resolved 6 Dec (D21)**:
  other doctors' visits now show only the clinical summary; private notes go only to the doctor who wrote them.
- Several list pages (for example the doctor's Appointments) do not show an error message if loading fails; the
  page stays empty. Forms and actions do show errors. Not changed to avoid broad edits before the demo.
- The appointment reference is `MED-` + 6 random digits with a unique index; a collision (about 1 in 900,000 per pair)
  would return a server error instead of retrying.

| Check | Result |
|---|---|
| Frontend unit tests (Vitest) | ✅ **65 / 65** (after the timeout fix; before it: 64 / 65, the timeout above, twice) |
| Production build | ✅ Succeeds; only the known budget warning (726.77 kB vs 500 kB) |
| `dotnet build backend/Medora.slnx` | ✅ 0 warnings, 0 errors |
| Backend integration tests | Not run by Claude (rule). Expected 74 at the time; superseded: **75 / 75 passed** (user, 6 Dec) |
| Line endings / original files | ✅ CRLF; 11 / 11 SHA-256 unchanged |

### Phase 8 evidence: documentation and demonstration readiness (5 Dec 2026)
- Updated: `README.md` (status, features, safeguards), `CLAUDE.md` (online-consultation and invitation rules),
  `docs/architecture.md` (API table rewritten from the real endpoint mappings, security section corrected),
  `docs/demo-guide.md` (supervisor demonstration sequence), `docs/team-setup-guide.md` (updating an existing
  install, safe backup of database **and** keys, new troubleshooting rows, online checks), `docs/decisions.md`,
  `docs/requirements-traceability.md`, this file and `docs/ai-usage-log.md`.
- New: `docs/release-readiness.md` (keep / never-upload lists, final commands, demo-day checklist).
- Installation review: `setup.ps1` applies all three migrations in order with `dotnet-ef database update` and never
  drops data. **A fresh installation was not performed** in this phase.
- `docs/github-workflow.md` and every repository URL were left unchanged (Phase 9 waits for explicit instructions).

### Final completion evidence (6 Dec 2026, Claude Code inside Claude Desktop; no database, API or LocalDB started)
**Privacy correction (D21).** `GET /api/patients/{id}/history` returned every record of a shared patient, including the
private `notes` written by other doctors. It now returns the full record only for the caller's own consultations; for
other doctors' visits `notes` is `null` (complaint, diagnosis, treatment, prescription and follow-up stay visible for
continuity of care, as the patient also sees them). Unchanged and re-confirmed: `GET /api/appointments/{id}/medical-record`
is limited to the appointment's own doctor and patient (other doctors get 404), patients never receive `notes`,
Admin has no route to medical records (403). No schema change, no migration, no stored record modified, frontend
unchanged (the history panels show only date, doctor and diagnosis). New integration test
`Two_doctors_sharing_a_patient_never_see_each_others_private_notes` (two doctors, one patient, Admin, an unrelated
doctor; asserts the other doctor's note text never appears in any response).

**Focused review (code review, not a penetration test).** All 60 route mappings re-listed with their policies; ownership
checks re-read for appointments, patients (doctors: own patients only), doctor schedule/leave/profile
(`CanManageDoctor`), reports (Staff; payments Admin-only), message log (Admin) and meeting links. No further
significant defect found. Remaining minor limitations are listed below rather than changed.

**Portability and secrets scan.** No machine-specific paths in `scripts/`, backend, tests or frontend sources; no key
files, `secrets.json`, certificates, `.env` or database files in the working tree. The only passwords and Zoom URLs
in source are obviously fictional test values (`test.medora.invalid`, `zoom.us/j/1234567890`). Scripts resolve the
repository root from their own location and keys/secrets from `%LOCALAPPDATA%` / user-secrets.

| Check | Result |
|---|---|
| `dotnet build backend/Medora.slnx` | ✅ 0 warnings, 0 errors (6 Dec) |
| Frontend unit tests (Vitest) | ✅ **65 / 65** (13 files, 6 Dec) |
| Production build | ✅ Succeeds; only the known budget warning (726.77 kB vs 500 kB) |
| Migrations vs model | ✅ No entity, DbContext or migration file changed; the existing `HasPendingModelChanges` test covers it when the user runs `dotnet test` |
| Backend integration tests | ✅ **75 / 75 passed** (user, VS Code, 6 Dec; 0 failed, 0 skipped), test time 165.5 s, build succeeded in 191.1 s. Includes the Phase 7 and D21 tests |
| Total automated tests | ✅ **140 / 140** (75 backend + 65 frontend) |
| Final browser re-check after the 6 Dec changes | **Pending** (user) |
| Fresh installation | **Not performed** |
| Line endings / original files | ✅ CRLF; 11 / 11 SHA-256 unchanged |

### Swagger/OpenAPI implementation evidence (10 Dec 2026, Claude Code inside Claude Desktop; no database, API or LocalDB started)
- Added `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1 (UI only) to `Medora.Api`; `Microsoft.AspNetCore.OpenApi` 10.0.15 was already present. New folder `backend/Medora.Api/Infrastructure/OpenApi/` (`MedoraOpenApi.cs`, `OpenApiEndpointCatalog.cs`, `OpenApiDocTypes.cs`); `Program.cs` changed only to register them (Development only). Decision D24.
- Inventory from the source and the runtime endpoint data source: **62 application endpoints** under `/api` in 20 modules, plus the development-only `GET /api/dev/mailbox` (excluded from OpenAPI on purpose).
- `dotnet build backend/Medora.slnx`: 0 errors; 6 warnings, all NU1902 NuGet advisories for the Identity 10.0.15 packages (not caused by this change, not upgraded).
- `dotnet test --filter FullyQualifiedName~Medora.Tests.OpenApi` (new `OpenApiTests.cs`, no database): **9 / 9 passed**. Covers: valid document; all 62 endpoints documented exactly once; summaries, tags and success responses; security requirements match the metadata; Swagger UI and its XSRF interceptor in Development; anonymous `401` and missing-antiforgery `400` still enforced; UI and document not exposed in Production.
- `docs/MEDORA_API_DOCUMENTATION.md` created (generated endpoint reference and data models from the OpenAPI output, plus hand-written overview, business rules, URLs, Swagger cookie/antiforgery procedure and Angular guide). All 114 JSON examples parse.
- Swagger UI opening in the browser was **confirmed by the user** on 10 Dec, after trusting the local HTTPS development certificate on that PC.
- **Pending (team, VS Code):** the full `dotnet test backend/Medora.slnx` (expected 84 = 75 + 9) and interactive Swagger calls signed in as each role.

## Open items / limitations (carried forward honestly)
- **Load-error messages:** several list pages (for example the doctor's Appointments) stay empty instead of showing an error if loading fails. Forms and actions do show errors.
- **Appointment reference collision:** `MED-` + 6 random digits with a unique index; a collision (very unlikely) returns a server error instead of retrying. The user can simply book again.
- **Doctor history scope:** a doctor who has (or had) any appointment with a patient, including a cancelled one, can read that patient's clinical summaries (never other doctors' private notes).
- **PowerShell execution policy:** Windows' default (Restricted) blocks the `.ps1` scripts. Each member chooses between allowing local scripts for their own account (`RemoteSigned`, CurrentUser) or the manual commands. The project never changes it.
- **npm 11 "allow-scripts":** `npm ci` holds back install scripts (esbuild, lmdb, msgpackr-extract) until approved. The build and tests still pass without them (verified in the clean copy).
- **SignalR real-time push not implemented.** Notifications are persistent and the header badge refreshes on navigation and every 30 s (polling). NFR-08 is only partially met.
- **Bundle budget warning** (726 kB raw). Possible later work: lazy-load NG-ZORRO table/modal styles, trim the icon set.
- **`ng build` sometimes does not exit after finishing** on this PC (the output is complete). A watchdog script was used for verification runs. Builds themselves succeed.
- **Lighthouse / formal performance test not run.** The measurement above is documented with its conditions.
- **Dev tooling `npm audit`**: 1 high (`tar`) + 10 moderate in the Angular CLI chain — accepted risk T10.
- **HTTPS dev certificate not trusted** (user decision). The proxy works; direct API calls in a browser show a warning.
- Doctor "report participation" is read-only reports of own data; there are no report-writing features (not required).
- Real email/SMS, 2FA and real payment gateways are out of scope (simulated, labelled).
- **Online consultation:** Medora does not create Zoom meetings, host or embed video, or record attendance (opening the link is not proof of attendance). The meeting link must be added manually by the doctor or an Admin. Join states in the browser use the browser clock (refreshed every 30 s); the server decides. A new patient who chooses "Register" from the login page does not keep the online-booking return address (they choose Online again in booking).

## Team repository (3 Dec 2026)
- History joined on `integration/medora-implementation`: group repository commits (nimi786) + Medora commits (merge commit `92644a2`), obsolete root scaffold removed (`9dc283c`). Merged tree identical to the tested `main`.
- New private team repository: https://github.com/savithdev/medora (`origin`). The old group repository is kept as the read-only remote `group` (push disabled) and is not used.
- The push and GitHub sign-in are performed by R. Savithkumar from VS Code (not by Claude Code). Teammates clone with the steps in `team-setup-guide.md` §3.
