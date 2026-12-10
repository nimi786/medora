# AI Usage Log — Medora (EEY4189)

This is a factual record of AI assistance, for the university AI usage declaration.
It records only what actually happened. The team reviews, tests and takes responsibility for all output.

## Tools

| Tool | Used for | Period | Source of record |
|---|---|---|---|
| ChatGPT (OpenAI) | Refining documentation: requirement descriptions, use-case summaries, monthly retrospectives, meeting minutes; grammar | Aug–Oct 2026 | Declared in the progress report §14 |
| Claude Design (Anthropic) | Generating the four HTML UI prototypes in `design-reference/` (Login, Patient Dashboard, Find Doctors, Book Appointment) | Before 30 Nov 2026 (export timestamp) | `design-reference/README.md` |
| Claude Code (Anthropic, desktop app) | Phase 1 assessment; Phase 2 scaffolding, documentation, schema and UI implementation (details below) | From 30 Nov 2026 | This log and the Git history |

> Note: progress report §7.2 says Figma would be used for UI design. The exported prototypes were actually produced with Claude Design, so the final declaration should state this.

## Claude Code session log

### 30 Nov 2026 — Phase 1: assessment (read-only)
- Read the progress report PDF (all 20 pages) and the PPTX (text of all 16 slides, plus the architecture, UI, use-case, JIRA and Git screenshots).
- Inspected the four design HTML files; verified the environment (Node, npm, .NET, Git, LocalDB).
- Produced a requirements checklist, RTM, design analysis, architecture proposal and schedule. The team and mentor reviewed and approved them, with changes (see `decisions.md`).
- Limitations recorded: the PDF Gantt chart is missing from the source; `_runtime` vendor files were only searched.

### 30 Nov 2026 — Phase 2: foundation
- Created `.gitignore`, `CLAUDE.md` and the `docs/` files (RTM, architecture, decisions, progress tracker, this log).
- Scaffolded the Angular 21 + NG-ZORRO 21 frontend and the ASP.NET Core 10 API and test projects; wrote the EF Core schema, migration, design tokens, application shell and Login screen.
- The human (R. Savithkumar) initialized Git manually after Windows Defender Controlled Folder Access blocked it.
- Build and test results: see `progress-tracker.md`. Only results that were actually run are recorded there.
- The session was interrupted on 30 Nov when the desktop app closed during the first Vitest run.

### 2 Dec 2026 — Phase 2: completion and verification
- Resumed from the interrupted step. Re-verified the workspace, Git state (no commits), original-file hashes (11/11) and that no stale processes were running.
- Ran Vitest once (6/6, later 7/7). Rebuilt the backend (0 warnings) and reran the SQL Server integration tests (10/10).
- Browser verification in the Claude desktop app's built-in browser: computed styles vs design tokens; mobile, tablet and desktop layouts; mobile drawer; the proxy → API → MedoraDev chain.
- **AI-introduced defect found and fixed:** the app shell crashed on first navigation (it read `ActivatedRoute.snapshot` too early). The original unit test missed it; a regression test was added. This is a useful reminder that AI-written code needed real-browser verification.
- Wrote the README; updated the RTM, decisions and progress tracker.
- From this point the user switched the session to Auto permission mode, with written boundaries (no destructive DB or file operations, no commits or pushes, no security or system changes).

### 2 Dec 2026 — Phase 2 commit, then Phases 3–9
- The user approved Phase 2. Claude Code ran the pre-commit checks (hashes, staged-file review, secret scan, `.gitattributes` to keep original files byte-identical) and made **one local commit** (`58b7b3d`) as authorised. Nothing was pushed.
- Assessed the `tar` dev-dependency vulnerability; no forced upgrade (accepted risk T10).
- The user then authorised continuous implementation of Phases 3–9. Claude Code wrote:
  - **Backend:** Identity auth (cookies, antiforgery, lockout, email verification, reset, invitations, deactivation); booking/slot service; patient, doctor and receptionist APIs; simulated payments, email/SMS and reminders; reports; demo seeder.
  - **Tests:** 31 backend integration tests and 13 frontend unit tests.
  - **Frontend:** all Angular screens for the three roles.
- Claude Code ran the full browser walkthrough and found and fixed defects (listed in `progress-tracker.md`). Two of them were AI-written test mistakes, corrected without weakening security.
- A random demo password was generated and stored in .NET user-secrets (outside Git); it was not written into any project file.
- **Human responsibility:** the team must review the code, run the demo themselves, and approve any commit. AI output was verified by automated tests and browser checks, but not by an independent human code review.

### 2 Dec 2026 — Diagnosing the "missing database" outside Claude Desktop
- The user tested Medora from VS Code and got SQL error 4060. Claude Code diagnosed it read-only: the Claude desktop app redirects AppData, so the LocalDB instance list, the encryption key and the user-secrets created during AI-run sessions were in a private package folder.
- **This was a side effect of running the database and API from inside the AI tool.** No data was lost. The user performed the recovery (backup, attach, copy key and secret) in their own terminal, following Claude's plan.

### 3 Dec 2026 — Team handover preparation
- Claude Code audited the repository and Git history for secrets (counts only; no secret values printed), removed machine-specific paths from the docs, and wrote `scripts/setup.ps1`, `start.ps1`, `stop.ps1`, `docs/team-setup-guide.md`, `docs/github-workflow.md` and a PR template.
- Verification actually performed: script parsing, the redirection guard (inside Claude Desktop), and a clean-copy build and test of the Git-visible files. A full scripted install was **not** run by Claude (unsafe in the redirected environment); the team must verify it on their own PCs (setup guide §9).
- No commit, push, remote or database change was made.
- Focused safety review requested by the user. Claude Code hardened the scripts (fail-safe redirection guard, orphan check for both databases, exact Angular Node range, stricter process ownership) and documented the process-scoped execution policy option. **An AI-introduced fail-open defect was found by testing and fixed:** the first guard passed when the `Packages` folder was missing. One guard test created a stray empty folder under `C:\Windows\System32\config\systemprofile`; it was found and removed straight away. `.claude/launch.json` was untracked at the user's request.
- **Human verification:** R. Savithkumar ran the scripts and all tests independently from VS Code (backend 31/31, frontend 13/13, status Healthy) and made project and database backups. The user then approved the local commit of Phases 3–9 and the handover work.
- With the user's approval, Claude Code joined the group repository's history (`nimi786/medora`, 3 commits by nimi786, authorship unchanged) with the Medora history in a merge commit, removed the obsolete scaffold in a separate commit, and set up the new private team repository `savithdev/medora` as `origin`. The old repository stays as a push-disabled remote. **The push and the GitHub sign-in are left to the user**, run from their own VS Code terminal, not by Claude Code.

### 5 Dec 2026 — New PC; supervisor change requests; Phase 0 and Phase 1 (landing page)
- On the user's new primary PC, Claude Code read the handover from the old PC and inspected the project read-only. It compared this copy with the official group repository `nimi786/medora` using read-only requests to GitHub's public API (file hashes: application code identical). After the user's revised instructions (decision D18), no further Git or GitHub operations of any kind were performed.
- Read-only assessment of the four supervisor requests (landing page, Receptionist → Admin, doctor password setup, online consultation). The user approved the plan and decisions D14–D18.
- **Phase 0:** amended `CLAUDE.md` (public landing page exception, approved Admin rename, local-only rule) and recorded D14–D18 and requirements FR-41, FR-42, FR-50 and FR-70.
- **Phase 1:** Claude Code wrote the public landing page (`features/public/`), its route, a "Back to Home" link on the auth pages, one icon and unit tests. Online consultation is shown as "coming soon" only. No backend or database change; nothing was started against LocalDB.
- **Human responsibility:** the user performs the manual browser checks listed in `progress-tracker.md` and approves the phase before Phase 2.
- The user reported that the landing page renders correctly in the running application and approved Phase 2.

### 5 Dec 2026 — Phase 2: Receptionist renamed to Admin
- Claude Code renamed the role across the backend (role constant, `AdminOnly` policy, all authorization checks, `/api/dashboard/admin`, seeder) and the frontend (role type, routes `/admin/*` with redirects from `/reception/*`, navigation, pages moved to `features/admin/`), and updated the tests and documentation.
- **Migration written by hand** (`20261205100000_RenameReceptionistRoleToAdmin`): an in-place rename of the existing role row with safety checks. Claude Code did not run `dotnet ef`, LocalDB, migrations, `dotnet run` or `dotnet test` (Claude Desktop redirects AppData). The model snapshot was updated to match; the user verifies with `has-pending-model-changes`.
- Verification run by Claude Code: `dotnet build` (backend and tests compile), Vitest and the production build — results in `progress-tracker.md`.
- **AI-introduced issues found and fixed during this phase:** (1) Git Bash `sed -i` silently converted every edited file from CRLF to LF (also the Phase 1 log entry and new files were LF); found with a byte-count audit and all affected files were restored to CRLF before the report. (2) A new route test configured TestBed twice in one test; fixed in the test (no application change).
- **Human responsibility:** the user backs up MedoraDev, applies the migration, runs the backend integration tests and the manual browser checklist from a normal VS Code terminal, and reports the results before Phase 3.

### 5 Dec 2026 — Phase 3: doctor sets the password once (with recovery after an unexpected PC restart)
- The user approved Phase 3 after checking the Admin role in the browser. Claude Code inspected the doctor workflow and reported honestly that the **reported duplicate password step was not present in the code**: the Admin form had no password field and the doctor already set the password once via the invitation. It fixed the real weaknesses it found (activation saved the password and the email confirmation in two steps; unchecked role assignment; invitation tokens not limited to doctor accounts; unclear "Reset Password" wording on the activation page; no email validation in the Admin form). No migration.
- **PC restart mid-phase:** the PC restarted unexpectedly after the four source files were edited. On resuming, Claude Code checked each file (byte counts, CRLF, no null bytes, all edit markers) and compiled the backend before continuing. No work was lost or redone; nothing was restored from the backup.
- Added 9 backend integration tests (not run by Claude: rule) and 7 frontend unit tests. Verification by Claude Code: `dotnet build`, Vitest and the production build — results in `progress-tracker.md`.
- **AI-introduced issue found and fixed:** one new frontend test typed an email with surrounding spaces, which the form validator rejects, so the test failed; fixed in the test only.
- **Human responsibility:** the user runs `dotnet test` and the Phase 3 browser checklist from VS Code and reports the results before Phase 4.

### 5 Dec 2026 — Phase 3 verified by the user; Phase 4: online consultation backend
- The user reported the Phase 3 browser check as successful and ran `dotnet test` from VS Code: **42 / 42 passed** (0 failed, 0 skipped). These results were recorded for Phases 2 and 3. The SQL error lines in that test log are expected output of tests that prove the database rejects double bookings and off-grid times.
- The user approved Phase 4. No separate detailed Phase 4 text existed beyond Requirement 4 and decision D17, so Claude Code implemented exactly those rules for the backend and database and recorded its own design choices in D17 (separate encrypted link table, Zoom host allow-list, join window, link deleted after the consultation, Admin can manage but not read the link).
- **Migration written by hand** (`20261205120000_AddOnlineConsultation`, additive only), with the model snapshot and Designer updated to match; a new test checks that the model and migrations agree. Claude Code did not run `dotnet ef`, LocalDB, migrations, `dotnet run` of the API or `dotnet test`.
- Because integration tests cannot run inside Claude Desktop, Claude Code compiled an exact copy of the new link validator in a throwaway console project in its scratchpad (no database, no API) and ran the 20 test URLs. This found a real gap (the framework percent-encodes `<` in the query, which hid it from the character check); fixed before the report.
- **AI-introduced issue found and fixed:** a nullability compiler warning in the new EF mapping (fixed with an explicit converter cast, not suppressed).
- **Human responsibility:** back up MedoraDev, apply the migration, run `dotnet test` and report the results before Phase 5. A real Zoom meeting test with fictional data happens in Phase 5.

### 5 Dec 2026 — Phase 4 verified by the user; Phase 5: online consultation frontend
- The user applied the migration and ran `dotnet test` from VS Code: **71 / 71 passed**; the app opened and the landing page showed "Coming soon". Recorded in the docs.
- Claude Code read the actual Phase 4 endpoints before writing UI code and used only their real fields. It wrote shared components (type badge, Join with an in-memory dialog, meeting-link manager), the booking type selector, and changes to the patient, doctor, Admin, Reports and landing pages, plus 26 frontend unit tests.
- One small backend change, reported openly: a `code` on the "online switched off" response, so the UI can explain it. The matching integration test assertion was added but not run by Claude (rule).
- Claude Code did not start LocalDB, the API, migrations or `dotnet test`. It ran Vitest (58 / 58), the production build and `dotnet build` (0 warnings).
- **AI-introduced issues found and fixed:** one TypeScript type error in the landing component (found by the compiler), and 3 failing new tests caused by wrong test assumptions (fixed in the tests). New files were created with LF line endings and normalised to CRLF before the report. A helper script was blocked by the PowerShell execution policy; the policy was not changed and direct file edits were used instead.
- No real or working Zoom meeting link was created; tests use an obviously fictional link. Online consultation is not advertised publicly.
- **Human responsibility:** run `dotnet test`, the manual browser checklist and a real Zoom test with two browser sessions and fictional data; approve or reject public enablement of the landing feature before Phase 6.

### 5 Dec 2026 — Phase 5 verified by the user; Phase 6: final system integration
- The user reported `dotnet test` **71 / 71 passed** (VS Code) and a successful manual test of the whole online workflow, including a real external Zoom meeting. They also reported one UI issue: the doctor's Consultation page showed "Link added", "Meeting link ready" and "Add the Zoom meeting link for this appointment first." at the same time. Recorded in the docs; no other manual results were assumed.
- Claude Code found the root cause by reading the code (the Join panel kept the error from a Join attempt made before the link was added). It fixed it in the component and added regression tests. Its first fix still let an old error return when the link status flipped back; a new test caught this, and the code (not the test) was changed to Angular's `linkedSignal`.
- Enabled the landing-page online section, removed the development preview, and added a small anonymous read-only endpoint `GET /api/clinic/features`, so the UI follows the server's online switch instead of guessing. No migration, no new dependency.
- Security and integration review (by reading the code and existing tests, not by running the API): link access, Admin privacy, encryption at rest, logs, notifications, reports, CSV, antiforgery and double-booking protection found intact. Two small corrections: the doctor is told to move the Zoom meeting after a reschedule, and resending a doctor invitation now invalidates earlier links (D19). New and extended integration tests were written but not run by Claude (rule).
- Claude Code ran Vitest (65 / 65), the production build and `dotnet build` (0 warnings). It did not start LocalDB, the API, migrations or `dotnet test`, and performed no Git or GitHub operations.
- Zoom is described everywhere as **external meeting-link integration**, not embedded video conferencing. Tests use only the obviously fictional link.
- **Human responsibility:** run `dotnet test` (expected 73 / 73) and the final manual checklist; approve before any further phase.

### 5 Dec 2026 — Phase 6 verified by the user; Phases 7 and 8: final security review and documentation
- The user reported `dotnet test` **73 / 73 passed** (70.9 s, build succeeded), Vitest 65 / 65, the landing page showing "Book Online Consultation" and the main manual checklist passed. Recorded in the docs; no other results were assumed.
- **Phase 7 (code review, not penetration testing):** Claude Code read every endpoint mapping and handler, the security configuration, the migrations and the frontend routes. Most areas were confirmed as correct and already covered by tests. Three small corrections were made (Patient role assignment checked; deactivated doctor accounts hidden from profile/slot endpoints for patients; `start.ps1` warns about pending migrations) with one new integration test. Design-level observations (doctors reading other doctors' private notes in a shared patient's history; silent load failures on some list pages; reference collision) were reported to the team instead of being changed.
- **AI-introduced issue found and handled honestly:** the full Vitest run failed twice with one *timeout* (5.4 s vs the 5 s default) in a routing test that lazy-loads real pages; run alone the file passed in 1.7 s. Claude Code gave the two real-router tests an explicit 15 s timeout without changing any assertion, and reported this instead of hiding it.
- **Phase 8:** documentation updated to match the code (the architecture API table was rewritten from the real endpoint mappings because the old one was a planning draft), the demonstration guide rewritten in the supervisor's requested order, a safe backup procedure (database **and** keys) added, and `docs/release-readiness.md` created. Zoom is described as external meeting-link integration throughout.
- Claude Code ran Vitest (65 / 65), the production build and `dotnet build` (0 warnings). It did not run LocalDB, the API, migrations, `dotnet test` or the PowerShell scripts (`start.ps1` was only parsed for syntax), did not perform a fresh installation, and performed no Git or GitHub operations.
- **Human responsibility:** run `dotnet test` (expected 74 / 74), back up `MedoraDev` and the key folder, perform a fresh-install check on a member's PC if wanted, and decide on Phase 9 separately.

### 6 Dec 2026 — Final completion session (privacy fix, review, verification, handover documentation)
- **Privacy correction (D21), proposed by the team after the Phase 7 report:** Claude Code changed one line of
  `AppointmentEndpoints.PatientHistory` so that other doctors' confidential `notes` are returned as `null` (the clinical
  summary stays shared). It wrote the integration test `Two_doctors_sharing_a_patient_never_see_each_others_private_notes`.
  A first draft of the test used the helper `TestData.At` (dates 400 days ahead), which the "no notes before the visit
  day" rule would have rejected; Claude Code noticed this while reading the helper and switched to past dates before
  any run. No schema change, migration, stored-data change or frontend change.
- **Focused review:** route mappings and ownership checks re-read; a scan for machine-specific paths, secrets, key
  files and real Zoom links found only fictional test values. No other code changed.
- **Verification run by Claude Code:** `dotnet build` (0 warnings, 0 errors), Vitest 65 / 65, production build
  (known budget warning only), CRLF audit and the 11 original-file hashes. **Not run:** `dotnet test`, LocalDB,
  migrations, the API and the scripts; no fresh installation; no Git or GitHub operations.
- **Human responsibility:** run `dotnet test backend/Medora.slnx` (expected 75 / 75), make the backup, and decide on
  Phase 9 separately.

### 6 Dec 2026 — Final results recorded, Phases 7 and 8 approved, source code frozen
- The user ran `dotnet test backend/Medora.slnx` in VS Code: **75 / 75 passed**, 0 failed, 0 skipped (tests 165.5 s,
  build succeeded in 191.1 s). With Vitest 65 / 65 that is **140 / 140** automated tests. The user approved Phases 7 and 8
  and froze the application source code; only documentation was updated afterwards.
- **Documentation error found and corrected by Claude Code:** during the earlier 6 Dec session a PowerShell edit
  command (list-precedence mistake) had replaced every line break in the original part of `docs/release-readiness.md`
  with a table-cell text, turning it into one long line; the final report of that session did not notice this. Claude
  Code found it while recording the results, restored the line breaks exactly (the inserted text was a unique marker)
  and re-split the one affected table row. No other file was affected (checked).
- Still pending and marked as such: final browser re-check after the 6 Dec changes, and a fresh installation on a
  clean PC. No Git or GitHub operations.

### 6 Dec 2026 — Phase 9: publication to the official team repository (user-authorized)
- The user explicitly authorized Git and GitHub operations for one task: publishing the final source to
  `https://github.com/nimi786/medora` (`main`), never to any other repository and never with force.
- Claude Code inspected the local repository (origin `savithdev/medora`, 66 uncommitted changes) and cloned the
  official repository into a separate folder (`Development\_medora-phase9\target`); the working project's Git
  configuration, branches and files were not changed apart from the documentation edits listed below. A full local
  backup (including `.git` and the uncommitted work, without generated folders) was made first.
- Findings: the repository is **public**; its `main` already contained the team's manual uploads (17 commits by
  nimi786 and SavithDev) and matched the final tested source byte for byte (143 / 143 files after Git normalisation),
  except `.github/pull_request_template.md`. All history was scanned: no secrets, keys, certificates, database files,
  user-secrets or real Zoom links; an old Angular build cache (`.angular/cache`, generated, no secrets) exists in
  earlier commits and is not in the current tree. The original PDF/PPTX and design-reference files were already public
  there (uploaded by the team).
- Changes published (documentation only, no application code): the missing PR template, active repository URLs in
  `README.md`, `docs/team-setup-guide.md` and `docs/github-workflow.md` (historical records kept), decision D22, the
  Phase 9 row in `progress-tracker.md` and this entry. One normal commit by the user's own Git identity (SavithDev) with
  the Claude co-author trailer, pushed as a fast-forward. The test suites were not re-run because the application source
  is unchanged (backend 75 / 75 and frontend 65 / 65 were reported by the user on 6 Dec).

### 10 Dec 2026 — Swagger/OpenAPI and API documentation

- Tool: Claude Code. Inspected every endpoint file, `Program.cs`, the DTOs, the options and the tests. Implemented Development-only OpenAPI metadata and Swagger UI (D24). Added `OpenApiTests.cs` and wrote `docs/MEDORA_API_DOCUMENTATION.md`; its endpoint reference is generated from the produced OpenAPI document, so it matches the code.
- Constraints kept: no endpoint, contract, business-logic, authentication, authorization, antiforgery, schema, migration, database or frontend change; no Git or GitHub operations; LocalDB, migrations, `dotnet run` and database-dependent tests were not run inside Claude Desktop. Only the new database-free OpenAPI tests were run (9 / 9).
- Not verified by Claude Code: the full 84-test backend suite and Swagger UI in a real browser (the user later confirmed that Swagger UI opens, after trusting the development certificate). Both are left to the team with exact commands. All examples use fictional data and the obviously fictional link https://zoom.us/j/0000000000.

### 10 Dec 2026 — Publication of the Swagger/OpenAPI change (user-authorized)

- The user explicitly authorized Git and GitHub operations for one task: publishing the Swagger/OpenAPI change to `https://github.com/nimi786/medora` (`main`), with no force push and no other repository.
- Claude Code cloned the official repository into a temporary folder; the working project's Git configuration was not changed. Official `main` (`9581ab7`) had no newer team commits. Only the Swagger/OpenAPI files and their documentation entries were copied; the 7 Dec supervisor-feedback documents (D23) stay local and unpublished.
- One normal commit by the user's own Git identity (SavithDev) with the Claude co-author trailer, pushed as a fast-forward. Test results are recorded only as actually run: OpenAPI tests 9 / 9 (Claude Code); full backend suite (84 expected) and interactive Swagger sign-ins pending.
