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

## Open items / limitations (carried forward honestly)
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

## Team repository (3 Dec 2026)
- History joined on `integration/medora-implementation`: group repository commits (nimi786) + Medora commits (merge commit `92644a2`), obsolete root scaffold removed (`9dc283c`). Merged tree identical to the tested `main`.
- New private team repository: https://github.com/savithdev/medora (`origin`). The old group repository is kept as the read-only remote `group` (push disabled) and is not used.
- The push and GitHub sign-in are performed by R. Savithkumar from VS Code (not by Claude Code). Teammates clone with the steps in `team-setup-guide.md` §3.
