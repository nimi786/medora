# Decision Log — Medora

These decisions were approved by the team (with the technical mentor) on **30 Nov 2026** after the Phase 1 assessment.
Entries marked **Assumption** are team proposals that the client (Ganesa Meds) has **not** confirmed.

| ID | Decision | Rationale | Status |
|---|---|---|---|
| D1 | SQL Server **LocalDB 2019** with EF Core 10, compatibility level **150**. Dedicated `MedoraDev` database; separate `MedoraTest` database for integration tests. Unrelated databases are never modified. | Already installed, so nothing to install. Matches the documented SQL Server plan. | Approved |
| D2 | New local Git repository in `C:\Users\Savith\Development\Medora`. The group repo (`nimi786/medora`, Angular scaffold only per the screenshot) must be reviewed before any merge or publish. No pushing without approval. | Windows Defender Controlled Folder Access blocked `git.exe` in `Documents`; the user moved the project rather than weaken security. | Approved |
| D3 | ASP.NET Core Identity + HttpOnly cookie, SameSite=Strict, lockout, role policies, **server-side antiforgery** (Angular `XSRF-TOKEN` cookie → `X-XSRF-TOKEN` header, validated by an API filter). | No tokens in browser storage; simpler than JWT refresh; works with SignalR. | Approved |
| D4 | **Simulated** payment gateway (LKR), clearly labelled. Payment statuses: Pending, Succeeded, Failed, Cancelled, Refunded. Unique transaction reference; at most one successful payment per appointment (filtered unique index). Receptionists can record cash payments. An appointment can be Confirmed while payment is Pending; appointment status and payment status are separate. **Refund rule (Assumption):** cancelling before the 2-hour cut-off marks a succeeded online payment as *Refunded (simulated)*; cancellations by the clinic are always refunded. | Matches the "Payment Status: Pending" in the original design; no real card data. | Approved |
| D5 | Email/SMS through database-backed **development adapters**, recorded in the `OutboundMessages` log and labelled "Simulated". Real in-app notifications plus a scheduled reminder background service. | No real credentials; must not misrepresent the integrations. | Approved |
| D6 | Three roles only. Receptionists manage patient and doctor accounts and non-clinical info. Doctors manage their own profile, schedule and availability. Receptionist accounts are seeded. Patients can never self-assign roles. Receptionists cannot read medical notes. Deactivation revokes sessions (security stamp). | Interprets the undefined "user management" and "system management" in R§6. | Approved |
| D7 | Patient check-in is a documented requirement (PPTX slide 8 architecture diagram). | Found in the source documents. | Approved |
| D8 | **Assumptions:** 30-minute slots, a 2-hour cancel/reschedule cut-off for patients, reminders 24 h and 2 h before. All configurable in `appsettings.json` (`Clinic` section). | Demonstration defaults, not client policy. | Approved |
| D9 | HTTPS, Identity PBKDF2 password hashing, Data Protection application-level encryption of NIC and clinical text. Key ring persisted at `%LOCALAPPDATA%\Medora\keys` (outside the repo). Minimal sensitive data; fictional data only. | LocalDB (Express) has no TDE. | Approved |
| D10 | Local `dotnet-ef` tool manifest, xUnit plus WebApplicationFactory integration tests against SQL Server, Vitest (Angular default). Playwright browsers and system software need separate approval. | | Approved |
| D11 | Accurate AI usage log (`docs/ai-usage-log.md`) covering ChatGPT, Claude Design and Claude Code. No fabricated evidence. | Academic integrity. | Approved |

## Technical decisions made during Phase 2

| ID | Decision | Rationale |
|---|---|---|
| T1 | Overlapping appointments are blocked at DB level by an **`AppointmentTimeBlocks`** table: each active appointment owns one row per 15-minute block, with a unique index on `(DoctorId, BlockStart)`. Appointment start and end must lie on the 15-minute grid (check constraints). Booking runs in a transaction; cancelling deletes the blocks. | SQL Server has no exclusion constraints. A unique index on start time alone would miss overlaps of different lengths. Unit blocks make *any* overlap a unique-key violation, which holds even under concurrency. |
| T2 | Overlapping doctor sessions and leave periods are blocked by **AFTER INSERT/UPDATE triggers** (with `UPDLOCK, HOLDLOCK`) that roll back on overlap, plus service-level validation. | A DB-level guarantee without exclusion constraints. EF is told about the triggers (`HasTrigger`). |
| T3 | Appointment times are `datetimeoffset(0)` stored at +05:30. Audit and created timestamps are UTC `datetime2`. | Asia/Colombo has no daylight saving, so this is unambiguous. |
| T4 | The Inter font is bundled locally via the `@fontsource/inter` npm package (SIL Open Font License 1.1). | Offline demo; licence permits redistribution. |
| T5 | Single API project (`Medora.Api`) with feature folders rather than a multi-project clean architecture. | Achievable before 8 Dec; easier to explain in the viva. |
| T6 | NG-ZORRO is themed through its **Less** variables, and only the component styles in use are imported (`src/styles/ng-zorro-theme.less`; `less` 4.9.1 added as a dev dependency). | The prebuilt NG-ZORRO CSS is ~640 kB. Selective import keeps global CSS at ~186 kB raw / 16 kB transferred (NFR-02). This is NG-ZORRO's documented customisation route. |
| T7 | The Angular bundle budget (500 kB initial warning) is **kept unchanged**. The 571 kB warning is reported and tracked instead of hidden. | User instruction; honest reporting. |
| T8 | Phase 2 routes for unbuilt screens show a labelled "Not implemented yet" placeholder with no sample data. | Avoids presenting unfinished features as working. |
| T10 | **Accepted risk (dev tooling only):** `npm audit` reports a high-severity issue in `tar@7.5.24` (17 GHSA advisories, mostly symlink/PAX extraction escapes), plus 10 moderate findings, all through `@angular/cli@21.2.31 → pacote`. The only npm fix is `@angular/cli` 22.3.0 (a major upgrade that breaks the mandated Angular 21), and forcing `tar@8` with an override is also a forced major change, so neither is applied. **Exposure:** `tar` runs only when the CLI unpacks downloaded packages (`ng add` / `ng update` / schematics), not during `ng build`, `ng serve` or `ng test`, and it is not in the browser bundle (`npm audit --omit=dev` = 0). **Mitigation:** don't run `ng add`/`ng update` with untrusted packages; re-check when a patched Angular 21.x CLI is released. | User decision 2 Dec 2026: no forced upgrades; document the risk. |
| T11 | `frontend/.vscode/mcp.json` (Angular CLI AI-server config that auto-runs an unpinned `npx -y @angular/cli`) is excluded from Git. | Avoids committing an auto-executing, unpinned tool configuration. |
| D12 | **Approved enhancement (2 Dec 2026):** patient email verification with ASP.NET Core Identity confirmation tokens; confirmed email required before patient login; resend with per-account throttle (60 s) and IP rate limit; token lifetimes: verification 24 h, reset 1 h, doctor invitation 72 h. | Team/mentor decision, not in the original client documents. | Approved |
| D13 | Phases 3–9 implemented continuously in one session (user directive, 2 Dec). Committed locally on 3 Dec after independent verification and user approval; not pushed. | Deadline. | Approved |
| T12 | The development mailbox is **in-memory only**, filled only when `DevMailbox:Enabled`, served only in Development to loopback callers. The persistent message log stores a token-free "safe body". | Tokens are never persisted or shown to receptionists. |  |
| T13 | **SignalR deferred**: the notification badge polls every 30 s and on navigation. | Time; core workflow first. Recorded as partial NFR-08. |  |
| T14 | The security stamp is validated on **every** request (`ValidationInterval = 0`), plus an `IsActive` check. | Immediate revocation on deactivation or password reset; acceptable cost at clinic scale. |  |
| T15 | The fallback authorization policy is "authenticated user"; endpoints opt out explicitly (`AllowAnonymous`). Anonymous requests to unknown `/api` routes therefore get 401, not 404. | Secure by default. |  |
| T16 | Doctors' private `notes` field is never returned to patients; patients see complaint/diagnosis/treatment/prescription only. | Found during E2E review. |  |
| T17 | Walk-in patients created by reception have no password; they activate online via "Forgot password" (email treated as confirmed by in-person verification). | No passwords handled by staff. |  |
| T18 | **Setup and start-up must run from a normal terminal.** `scripts/setup.ps1` and `start.ps1` detect AppData redirection (a probe file written to `%LOCALAPPDATA%\Medora` that appears under `Packages\*\LocalCache`) and refuse to run. Package identity (`GetCurrentPackageFullName`) can't be used: Claude's child processes report none, yet are still redirected. | Incident 2 Dec 2026 (see progress tracker). |  |
| T22 | `.claude/launch.json` (Claude Desktop preview-server config) is untracked and git-ignored. | User decision 3 Dec 2026: machine-specific, and runs servers in the redirected environment. |  |
| T19 | The project never changes the PowerShell execution policy. Members choose the temporary process-scoped `RemoteSigned` (this window only), `RemoteSigned` for CurrentUser, or the documented manual commands. The scripts start server windows with `-Command`, not script files. | User rule: no bypassing execution policies. |  |
| T20 | **Done 3 Dec 2026:** the group repository `nimi786/medora` history (3 commits) was joined with the Medora history on `integration/medora-implementation` (`git merge --allow-unrelated-histories`), the obsolete root scaffold was removed in its own commit, and the result became `main` of the new **private** team repository `savithdev/medora` (pushed to an empty repository, no force). `nimi786/medora` is kept as a read-only remote `group` and was never pushed to. | Team decision: private repository (original university and client documents), preserved histories, no rewrite. | Approved |
| T21 | Each member has their own database, Data Protection keys and demo password. Database files and keys are never shared or committed. | Encrypted columns are only readable with the keys of the PC that wrote them. |  |
| T9 | Solution file is `backend/Medora.slnx` (the .NET 10 default format); the `dotnet-ef` local tool manifest is at the repo root (`dotnet-tools.json`). | Created by the .NET 10 SDK templates. |

## Original source file hashes (SHA-256, recorded 30 Nov 2026, re-verified after the move)

```
3C7EDE605D0DFF88709197E1F3324125B8F3D159CA09F71090A777AA43E83554  docs\Medora project progress report.pdf
A221A06414B7B8E486CE03349DBAA1E814881A8F6D186CE666EE70F76D9BB3D5  docs\medora.pptx
506EF1E9A4013ACCE7D60C6EDD0E44CE4218DDB9778E6E3DB9288EE4CB0CDD62  design-reference\Book.dc.html
3F6EE82C64923BC71D344235BA783727782016835748C0F499BDC6900D604B19  design-reference\canvas.json
E7CD7873C9E5FD7A6033FD445BAD113D25929A069877083FC7B33BE761A83C3D  design-reference\Dashboard.dc.html
95BAB05D0FB3FC463F350BDDE90D221F0D2495DA7940736065B2203D3D7BE0DD  design-reference\FindDoctors.dc.html
7EE25D6FF9E6C1045C40ECE09537260FC4053D784F25F8D30A2ADDCC3DD98EA9  design-reference\Main.dc.html
6848B47F0327DC63823607FBF29525F6A84D1BCD64F64443E1D476C49024278F  design-reference\README.md
35F4F974F4B2BCD44DA73963347F8952E341F83909E4498227D4E26B98F66F0D  design-reference\_runtime\react-dom.js
D949F1C3687AEDADCEDAC85261865F29B17CD273997E7F6B2BFC53B2F9D4C4DD  design-reference\_runtime\react.js
56D57737C916ACBE51D722341AFA07D6C47F511E6B3E4ADA0394015EFDB165A6  design-reference\_runtime\support.js
```
