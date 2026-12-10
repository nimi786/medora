# Medora — Final Release-Readiness Checklist (updated 6 Dec 2026)

This checklist prepares the **local** project for handover and the 8 Dec 2026 demonstration. It does **not**
authorize any upload: GitHub work (Phase 9) waits for the team's separate, explicit instructions. The repository URL
in the docs is unchanged.

## 1. Verification status (actual results only)

| Check | Result | Who / when |
|---|---|---|
| Backend integration tests (`dotnet test`, MedoraTest) | **73 / 73 passed**, 0 failed, 0 skipped | User, VS Code, 5 Dec (after Phase 6) |
| Backend integration tests after the Phase 7 and D21 fixes (final) | **75 / 75 passed**, 0 failed, 0 skipped (tests 165.5 s; build succeeded, 191.1 s) | User, VS Code, 6 Dec |
| Frontend unit tests (Vitest) | **65 / 65 passed** | Claude Code, 6 Dec |
| **Total automated tests** | **140 / 140 passed** (75 backend + 65 frontend) | 6 Dec |
| Frontend production build | Succeeds; only the known initial-bundle budget warning (726.77 kB vs 500 kB) | Claude Code, 6 Dec |
| Backend compile (`dotnet build`) | 0 warnings, 0 errors | Claude Code, 6 Dec |
| Manual browser checklist, all roles | Passed on 5 Dec; **final browser re-check after the 6 Dec changes pending** | User, 5 Dec / pending |
| Real external Zoom consultation (two browser sessions) | Passed | User, 5 Dec |
| Source scan (paths, secrets, keys, real Zoom links) | Nothing found; only fictional test values | Claude Code, 6 Dec |
| Fresh installation on a clean PC | **Not performed.** Migration order and setup flow checked by code review only | Each member (§5) |
| Original PDF / PPTX / design-reference files | 11 / 11 SHA-256 unchanged | Claude Code, 6 Dec |
| **Swagger/OpenAPI (D24):** backend compile after the change | Succeeded, 0 errors. 6 warnings, all NuGet audit **NU1902** advisories for `Microsoft.AspNetCore.Identity.EntityFrameworkCore` / `Microsoft.Extensions.Identity.Core` 10.0.15 (GHSA-47j5-f64q-w7xc). They come from a published advisory, not from the change; the packages were not upgraded (out of scope) | Claude Code, 10 Dec |
| Swagger/OpenAPI: new `OpenApiTests` (no database) | **9 / 9 passed** | Claude Code, 10 Dec |
| Full backend suite after D24 (75 existing + 9 new = **84** expected) | **Pending**: needs LocalDB, so run it in VS Code | User |
| Swagger UI opens in the browser at https://localhost:7149/swagger | **Confirmed** after trusting the local HTTPS development certificate on that PC | User (R. Savithkumar), 10 Dec |
| Interactive Swagger calls: sign-in as Patient, Doctor and Admin | **Pending** (procedure in `MEDORA_API_DOCUMENTATION.md` §F) | Team |

## 2. Source files to keep (version-controlled)
- `README.md`, `CLAUDE.md`, `.gitignore`, `.gitattributes`, `dotnet-tools.json`, `.github/pull_request_template.md`
- `scripts/` — `setup.ps1`, `start.ps1`, `stop.ps1`, `_common.ps1`
- `backend/Medora.slnx`, `backend/Medora.Api/**` (including `Data/Migrations/*` — all three migrations, their
  Designer files and `MedoraDbContextModelSnapshot.cs`), `appsettings.json`, `appsettings.Development.json`
  (no secrets: LocalDB connection with Windows authentication only), `Properties/launchSettings.json`
- `backend/Medora.Tests/**`
- `frontend/` sources: `src/**`, `public/**`, `angular.json`, `package.json`, **`package-lock.json`**, `tsconfig*.json`,
  `proxy.conf.json`, `frontend/.gitignore`, `frontend/.vscode/{extensions,launch,tasks}.json` (Angular CLI defaults,
  no secrets)
- `docs/*.md` and the **original** `docs/*.pdf`, `docs/*.pptx` and `design-reference/**` (read-only; hashes in
  `docs/decisions.md`)

## 3. Never upload (local, generated or sensitive)

| Item | Where | Why | Covered by `.gitignore` |
|---|---|---|---|
| Data Protection **encryption keys** | `%LOCALAPPDATA%\Medora\keys\key-*.xml` | Decrypt NIC, clinical notes and meeting links | Outside the repo (`**/keys/` also ignored) |
| Demo password (user-secrets) | `%APPDATA%\Microsoft\UserSecrets\…\secrets.json` | Secret | Outside the repo (`**/secrets.json` also ignored) |
| Database files and backups | `%USERPROFILE%\MedoraDev*.mdf/.ldf`, `MedoraTest*`, any `.bak` | Personal local data, encrypted with personal keys | `*.mdf`, `*.ldf` (keep `.bak` files outside the repo) |
| Backup folders | `%USERPROFILE%\MedoraBackup\…` | Contain keys | Outside the repo |
| HTTPS dev certificate / `*.pfx`, `*.pem`, `*.key` | Windows certificate store | Private key | Yes |
| `.env*`, `appsettings.*.local.json` | — | Secrets | Yes |
| Build output | `**/bin/`, `**/obj/`, `frontend/dist/`, `frontend/.angular/` | Generated | Yes |
| Packages | `node_modules/` | Restored by `npm ci` | Yes |
| Test output | `TestResults/`, `*.trx`, coverage | Generated | Yes |
| Run state | `.medora-run/` | Process ids of one PC | Yes |
| Claude local settings | `.claude/settings.local.json`, `.claude/launch.json` | Machine-specific | Yes |
| Real Zoom links, real personal data, real credentials | — | Privacy | Never type them into tracked files |

Present locally at review time (all ignored, none to be uploaded): `.medora-run/`, `frontend/.angular/`,
`frontend/dist/`, `node_modules/`, `bin/`, `obj/`.

## 4. Final verification commands (normal VS Code PowerShell, repository root)
```powershell
.\scripts\stop.ps1
```
```powershell
dotnet build backend/Medora.slnx
```
```powershell
dotnet test backend/Medora.slnx
```
```powershell
npm.cmd --prefix frontend test -- --watch=false
```
```powershell
npm.cmd --prefix frontend run build
```
```powershell
.\scripts\start.ps1
```
No new migration was added in Phases 6–8, on 6 Dec or with the Swagger/OpenAPI change (10 Dec), so an existing
`MedoraDev` needs no update. After `start.ps1`, open https://localhost:7149/swagger (Development only) and follow
`docs/MEDORA_API_DOCUMENTATION.md` §F to sign in through Swagger UI.

## 5. Fresh-install path (to be performed by a member; not claimed as done)
`.\scripts\setup.ps1` on an empty LocalDB applies, in order, `20261130093829_InitialSchema` (creates the schema and
the three fixed roles, the third still named Receptionist) → `20261205100000_RenameReceptionistRoleToAdmin` (renames
that row to Admin, same ID) → `20261205120000_AddOnlineConsultation` (additive). On first start the API creates the
keys and seeds the fictional demo data (the seeder stops with a clear message if the Admin role is missing). An
integration test asserts that the model and the migrations agree (`HasPendingModelChanges() == false`). Follow
`docs/team-setup-guide.md` §9 and record the result.

## 6. Demonstration-day checklist
1. [ ] Back up `MedoraDev`, the key folder and (optionally) the user-secrets folder (team-setup-guide §6, "Safe backup").
2. [x] `dotnet test` 75 / 75 and Vitest 65 / 65 (6 Dec). Source code frozen since 6 Dec.
3. [ ] `.\scripts\start.ps1` → healthy, no "missing migrations" warning; `/status` Healthy, compatibility level 150.
4. [ ] Demo password known (`dotnet user-secrets list --project backend/Medora.Api`); three browser sessions ready.
5. [ ] Zoom meeting scheduled in the doctor's own account; participant link copied (not the host link).
6. [ ] Plan the online booking so its join window (15 min before start → 30 min after end) is open during step 10.
7. [ ] Notifications/Zoom pop-ups on the presenting PC silenced; browser zoom at 100 %.
8. [ ] Fallback: if Zoom or the internet fails, show the link management, the "too early / link ready" states and the
       Admin privacy instead, and explain that joining opens an external Zoom tab.
9. [ ] After the demo: `.\scripts\stop.ps1`.

## 7. Handover summary (for another computer)
**Folder structure**
```
Medora/
  README.md, CLAUDE.md, .gitignore, .gitattributes, dotnet-tools.json
  scripts/            setup.ps1, start.ps1, stop.ps1, _common.ps1
  backend/            Medora.slnx, Medora.Api/ (Domain, Data + Migrations, Features, Infrastructure), Medora.Tests/
  frontend/           Angular 21 app (src/app/{core,layout,shared,features}, src/styles), proxy.conf.json
  docs/               editable *.md + original PDF/PPTX (read-only)
  design-reference/   original design export (read-only)
```

**Required software:** Windows 10/11, Git, .NET 10 SDK, Node.js 24 LTS (npm 11), SQL Server 2019 Express **LocalDB**,
VS Code (recommended). No administrator rights, no global Angular CLI. Run everything from a normal PowerShell window
or the VS Code terminal, never inside the Claude desktop app.

**Fresh installation** (repository root; full guide: `docs/team-setup-guide.md`):
```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy RemoteSigned
```
```powershell
.\scripts\setup.ps1
```
```powershell
.\scripts\start.ps1
```
`setup.ps1` restores packages, asks for a demo password (user-secrets), creates `MedoraDev` and applies all three
migrations; the first `start.ps1` creates the encryption key and seeds the fictional demo data.

**Existing installation:** `.\scripts\start.ps1` to start, `.\scripts\stop.ps1` to stop. If `start.ps1` warns about
missing migrations: stop, back up (below), then `.\scripts\setup.ps1`.

**Backups** (team-setup-guide §6, "Safe backup"): `MedoraDev` with `BACKUP DATABASE … WITH COPY_ONLY` (reads only), the
key folder `%LOCALAPPDATA%\Medora\keys` (**required**: without it the encrypted fields of the backup are unreadable)
and optionally the user-secrets folder `%APPDATA%\Microsoft\UserSecrets\medora-api-dev`. Keep the backup folder
private, outside the repository; never share it in a chat or shared drive.

**Never upload:** see §3 (keys, user-secrets, database and backup files, certificates, `.env`, build output,
`node_modules`, test output, `.medora-run`, Claude local settings, real Zoom links or personal data).
