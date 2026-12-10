# Medora – Smart Clinic Appointment System

*Be Healthy, Be Happy* — a clinic appointment system for **Ganesa Meds (Pvt) Ltd**.
University project: The Open University of Sri Lanka, EEY4189 Software Design in Group.

> **Status (6 Dec 2026): ready for the final demonstration on 8 Dec 2026.** Patient, Doctor and Admin portals work end
> to end against SQL Server. Last verified by the team: **73 / 73** backend integration tests and **65 / 65** frontend
> unit tests passed, plus manual browser checks and a real external Zoom consultation. After the final security fixes
> the team ran the full backend suite again: **75 / 75 passed** (6 Dec; 140 / 140 automated tests in total). Details and
> known limitations: [`docs/progress-tracker.md`](docs/progress-tracker.md). Demonstration script:
> [`docs/demo-guide.md`](docs/demo-guide.md).

## Features
- **Public landing page** at `/`: services, three-step booking, online consultation, about, sign in / register.
- **Patients:** registration with email verification, doctor search by name, specialization and date, booking
  **in-person visits or online video consultations**, rescheduling and cancelling (2-hour cut-off), simulated
  payment, notifications, reminders and consultation summaries.
- **Doctors:** dashboard, appointments, consultation notes (encrypted), completion and no-show, own patients' history,
  weekly schedule and leave, Zoom meeting-link management and joining online consultations, own reports.
- **Admin** (the former Receptionist role, renamed in place): bookings for patients, cash payments, check-in for
  in-person visits, reminders, patient and doctor accounts, **doctor invitations** (the doctor sets their own password
  once), meeting links without ever seeing them, reports with payments and CSV export, simulated message log.
- **Online consultation = external Zoom meeting-link integration:** the doctor creates the meeting in their own Zoom
  account and adds the participant link; Medora validates and encrypts it and lets only the patient and the assigned
  doctor open it during the join window. Medora does not host, embed or record video, and opening the link does not
  prove attendance.
- **Notifications and reminders:** in-app notifications and simulated email/SMS, automatic reminders 24 h and 2 h
  before, online-specific wording (never containing the link).
- **Reports:** appointments by status, doctor, channel and consultation type, patient activity, payments (Admin), CSV.

| Layer | Technology |
|---|---|
| Frontend | Angular 21.2, TypeScript 5.9, SCSS, NG-ZORRO 21.3 (Less-themed with the Medora tokens), Inter font bundled locally |
| Backend | ASP.NET Core 10 Web API, EF Core 10.0.15, ASP.NET Core Identity, ASP.NET Data Protection. SignalR push was deferred and is not implemented: notifications poll every 30 s (decision T13) |
| External | Zoom, only through participant links that doctors create in their own accounts (no Zoom API, SDK or credentials) |
| Database | SQL Server **LocalDB 2019** — `MedoraDev` (development) and `MedoraTest` (integration tests), compatibility level 150 |
| Tests | xUnit + WebApplicationFactory against real SQL Server; Vitest for Angular |

## Quick start (new team member)
**Full instructions: [`docs/team-setup-guide.md`](docs/team-setup-guide.md)**, covering software to install, the
PowerShell execution policy, troubleshooting and a fresh-install checklist. Team Git workflow:
[`docs/github-workflow.md`](docs/github-workflow.md).

> ⚠️ Run setup and start-up from a **normal PowerShell window or the VS Code terminal**, never inside the Claude
> desktop app. It is a packaged Windows app that redirects AppData, so LocalDB, the demo password and the encryption
> keys would end up where your normal terminal cannot see them. The scripts detect this and refuse to run there
> (team-setup-guide §7).

Prerequisites: Git, .NET SDK 10, Node.js 24 LTS, SQL Server 2019 Express LocalDB. No global Angular CLI and no
administrator rights are needed to set up or run Medora. Use `npm.cmd` / `npx.cmd`.

Official team repository (public): **https://github.com/nimi786/medora**
```powershell
git clone https://github.com/nimi786/medora.git Medora
```
```powershell
cd Medora
```

From the folder where you cloned the repository:
```powershell
.\scripts\setup.ps1
```
```powershell
.\scripts\start.ps1
```
```powershell
.\scripts\stop.ps1
```

- **`setup.ps1`** (safe to repeat) checks the software, starts LocalDB, runs `dotnet tool restore`, `dotnet restore`
  and `npm ci`, creates an HTTPS dev certificate (not trusted), asks you to choose a demo password (saved in .NET
  user-secrets, **outside Git**), and runs EF Core migrations to create or update `MedoraDev`. It never drops, resets
  or overwrites a database. Add `-RunTests` to also run all tests.
- **`start.ps1`** opens the API and web app in two windows, waits until web app → API → database answers, then opens
  http://localhost:4200. On the first start the API creates its encryption key in `%LOCALAPPDATA%\Medora\keys` and
  seeds the fictional demo data (idempotent; dates relative to today).
- **`stop.ps1`** stops only Medora's own processes.

Windows' default execution policy (Restricted) blocks `.ps1` files. The project never changes it for you. The
simplest option is temporary and affects only the current window:
`Set-ExecutionPolicy -Scope Process -ExecutionPolicy RemoteSigned`. It ends when you close that window, and no Windows
setting is changed. Alternatives are a per-user setting (your decision) or the manual commands below (team-setup-guide §2 and §5).

## Manual setup (same steps, no scripts)
From the repository root:
```powershell
dotnet tool restore
```
```powershell
npm.cmd ci --prefix frontend
```
```powershell
dotnet user-secrets set DemoData:Password "<choose-a-password>" --project backend/Medora.Api
```
```powershell
dotnet tool run dotnet-ef database update --project backend/Medora.Api
```

`database update` creates or updates **only** the `MedoraDev` database. It never drops anything.
Demo accounts are listed in `docs/demo-guide.md`.

## Run the application manually (two terminals)

**Terminal 1 – API** (https://localhost:7149):
```powershell
dotnet run --project backend/Medora.Api --launch-profile https
```

**Terminal 2 – Web app** (http://localhost:4200):
```powershell
npm.cmd --prefix frontend start
```

Then open:
- http://localhost:4200 — sign in or create a patient account
- http://localhost:4200/dev/mailbox — **development-only** simulated mailbox (verification/reset/invitation links). It exists only when the API runs in Development and only answers requests from this computer.
- http://localhost:4200/status — live check of web app → API → SQL Server (after signing in)
- https://localhost:7149/api/health — raw health JSON

The Angular dev server proxies `/api` and `/hubs` to the API (`frontend/proxy.conf.json`), so the browser only ever
talks to one origin. The ASP.NET Core development certificate is **not trusted** on this PC. The proxy accepts it,
but opening `https://localhost:7149` directly shows a browser warning. Trusting it (`dotnet dev-certs https --trust`)
changes Windows certificate trust and is the owner's decision.

## Build and test
```powershell
dotnet build backend/Medora.slnx
```
```powershell
dotnet test backend/Medora.slnx
```
```powershell
npm.cmd --prefix frontend run build
```
```powershell
npm.cmd --prefix frontend test -- --watch=false
```

The backend tests run against the **`MedoraTest`** database (created automatically if missing). They insert fictional
rows and delete only the rows they created. They never touch `MedoraDev` and never drop or reset a database.

## API documentation (Swagger / OpenAPI)
- **Full reference:** [docs/MEDORA_API_DOCUMENTATION.md](docs/MEDORA_API_DOCUMENTATION.md) covers all 62 application endpoints
  plus the development mailbox: roles, ownership rules, request and response examples, status codes, and an Angular
  integration guide.
- **Swagger UI (Development environment only):** https://localhost:7149/swagger. The OpenAPI 3.1 JSON is at
  https://localhost:7149/openapi/v1.json. Neither is mapped in any other environment.
- **Cookie sign-in, not JWT.** In Swagger UI, run `GET /api/auth/antiforgery`, then `POST /api/auth/login` with a demo
  account. The browser keeps the session cookie, and the page adds the `X-XSRF-TOKEN` header automatically. The
  Authorize button is not needed. Swagger calls change real `MedoraDev` data; use fictional data only.
- If the development certificate is not trusted on your PC, accept the browser warning when opening https://localhost:7149
  directly (see above).

## Repository layout
```
scripts/                setup.ps1, start.ps1, stop.ps1 (+ shared _common.ps1)
backend/Medora.Api      Web API: Domain/, Data/ (DbContext + migrations), Features/, Infrastructure/
backend/Medora.Tests    xUnit integration tests (SQL Server)
frontend/               Angular app: src/app/{core,layout,shared,features}, src/styles (tokens + NG-ZORRO theme)
docs/                   Original PDF/PPTX (read-only) + RTM, architecture, decisions, progress, AI-usage log
design-reference/       Original Claude Design export — visual source of truth (read-only)
CLAUDE.md               Permanent project rules for AI-assisted development
```

> Note: on this PC `ng build` occasionally keeps running after printing "Output location". The build has finished
> at that point and `Ctrl+C` is safe.

## Key safeguards (all covered by automated tests)
- Cookie authentication (HttpOnly, Secure, SameSite=Strict), server-side antiforgery on every POST/PUT/DELETE,
  lockout after 5 failures, rate-limited auth endpoints, confirmed email required, and immediate session revocation on
  deactivation or password reset.
- Exactly three roles; patients can never assign themselves a role; Admins (formerly Receptionist) can never read medical notes;
  doctors see only their own patients; a doctor's private notes are returned only to that doctor (never to the
  patient, another doctor or the Admin, D21).
- **Meeting links:** HTTPS Zoom links only, encrypted at rest, returned only to the assigned doctor (for editing) and
  to the patient or assigned doctor when joining inside the window; never to the Admin, and never in lists,
  notifications, emails, reports, CSV, audit rows or logs; deleted when the consultation ends (D17).
- **Doctor invitations:** single-use, expire after 72 h, and a resend cancels earlier links (D16, D19).
- **No overlapping appointments** for a doctor or a patient: 15-minute time blocks with unique indexes (decision T1).
- **No overlapping doctor sessions or leave**: SQL triggers (decision T2).
- **At most one successful payment per appointment**: filtered unique index (D4).
- **Medical notes and NIC encrypted at rest** with ASP.NET Data Protection. Keys live in `%LOCALAPPDATA%\Medora\keys`, outside the repository (D9).

## Data and integrity rules
- Fictional data only. No real card data: payments, email and SMS are **simulated** and labelled as such.
- `docs/` and `design-reference/` are original sources and must not be modified. Their SHA-256 hashes are in `docs/decisions.md`.
