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
