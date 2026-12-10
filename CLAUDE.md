# CLAUDE.md — Medora permanent project instructions

**Medora – Smart Clinic Appointment System** ("Be Healthy, Be Happy") for the client Ganesa Meds (Pvt) Ltd.
The project is for OUSL EEY4189 Software Design in Group. The final demo is on **8 December 2026**.
The team is Y. Sukirthan, M. Nimalraj and R. Savithkumar. Claude acts as a senior engineer and mentor, explaining its decisions in simple language.

## Workspace
- The project root is the folder where the repository is cloned (each team member's own path). Never hard-code a machine-specific path.
- On R. Savithkumar's PC, the old copy in `Documents\Medora` is a **read-only backup**. Never modify it. Windows Defender Controlled Folder Access blocks Git there.
- **Claude Desktop redirects AppData** (it is a packaged Windows app). Never create, migrate or start the database or the API from inside Claude Desktop. The user runs `scripts/setup.ps1` and `scripts/start.ps1` in a normal PowerShell or VS Code terminal. See `docs/team-setup-guide.md`.
- `docs/` (PDF and PPTX) and `design-reference/` are **original sources. Never modify, move or delete them.** Their SHA-256 hashes are recorded in `docs/decisions.md`.

## Mandatory stack (do not substitute)
- Angular 21 + TypeScript + SCSS + **NG-ZORRO 21**, in `frontend/`. No React, Next.js or other frameworks. The React files in `design-reference/_runtime` are reference only.
- ASP.NET Core 10 Web API + EF Core 10 + SignalR, in `backend/`. The xUnit tests are in `backend/Medora.Tests`.
- SQL Server **LocalDB 2019**, using EF compatibility level **150**.
  - Development database: `MedoraDev`
  - Integration-test database: `MedoraTest`
- Use `npm.cmd` / `npx.cmd`. Never change the PowerShell execution policy, and never require a global Angular CLI.
- API description (D24, 10 Dec 2026): `Microsoft.AspNetCore.OpenApi` generates the document. `Swashbuckle.AspNetCore.SwaggerUI`
  provides the UI only; no other OpenAPI generator is used. Both are served in **Development only**
  (`/openapi/v1.json`, `/swagger`), and authentication is cookie-based: never add JWT or a bearer scheme.
  - The metadata lives in `backend/Medora.Api/Infrastructure/OpenApi/`.
  - When an endpoint is added or changed, update `OpenApiEndpointCatalog.cs`, the documentation-only records in
    `OpenApiDocTypes.cs` (for anonymous responses) and `docs/MEDORA_API_DOCUMENTATION.md`. `OpenApiTests` fails when an
    endpoint is undocumented or the endpoint count changes.

## Roles (exactly three, never add a fourth role or a superuser)
Patient, Doctor and Admin. The permission matrix is in `docs/architecture.md`.
- **Admin is the former Receptionist role** (decision D15, 5 Dec 2026), renamed in place by the EF migration
  `RenameReceptionistRoleToAdmin` (same role ID). It is a rename only: Admin keeps exactly the Receptionist
  permissions, gains no superuser rights and never sees private medical notes. The demo account email
  `reception@medora.example` and the stored appointment channel value `Reception` are kept on purpose.
Permissions are enforced **on the backend**: policies plus resource-ownership checks.
- Patients can never assign themselves roles.
- Admins never see confidential medical notes. A doctor's private notes go only to the doctor who wrote them: other
  doctors of the same patient see the clinical summary only, and patients never see private notes (D21).
- Deactivated users lose access immediately, including existing sessions (security-stamp validation).

## Security rules
- Identity + HttpOnly cookie auth with SameSite=Strict, lockout, and **server-side antiforgery validation** using Angular's `XSRF-TOKEN` → `X-XSRF-TOKEN`.
- Use a same-origin dev proxy (`/api`, `/hubs`) so the browser never makes cross-site requests.
- Sensitive patient and medical fields use application-level encryption (Data Protection).
  - Keys live **outside the repo**, in `%LOCALAPPDATA%\Medora\keys`.
- No secrets in committed files. Dev passwords go in .NET user-secrets.
- Use fictional demo data only. Never expose reset tokens or medical data to unauthorized users.
- Collect no real card data. The payment gateway is **SIMULATED** and labelled as such. The same applies to email and SMS (dev adapters plus a database message log).
- **Online consultation (D17) is external Zoom meeting-link integration only.** No embedded video, Zoom API, SDK,
  credentials, paid service or generated links. Links are validated (HTTPS, Zoom hosts), encrypted, never returned to
  Admin, never placed in lists, notifications, emails, reports, CSV, audit rows or logs, and deleted when the
  consultation ends. Tests use only obviously fictional links. Opening a link is not proof of attendance.
- Doctor invitations are single-use and expire; a resend rotates the security stamp so earlier links stop working (D19).

## Data rules
- Prevent double booking with DB constraints **and** serializable transactions. This must block *overlapping* intervals, not just identical start times.
- Doctor sessions and leave periods must not overlap.
- Clinic-facing time zone is **Asia/Colombo** (+05:30). Appointment times are stored as `datetimeoffset`; audit timestamps are in UTC.
- Seed data must be idempotent, and demo appointment dates are generated relative to "today".
- **Never drop, reset or re-create a database without explicit approval.** Never touch unrelated databases.

## UI rules
The four `design-reference/*.dc.html` files are the visual source of truth.
- Tokens: primary `#2563EB`, dark `#1D4ED8`, teal `#14B8A6`, background `#F8FAFC`, cards `#FFFFFF`, text `#0F172A`, secondary text `#64748B`, borders `#E2E8F0`, active nav `#EFF6FF`.
- Font: Inter, bundled locally. Radii 8/10/12px. Controls are 44px tall.
- Layout: sidebar 240px, header 64px, content padding 32px, max width 1100px.
- The tokens are in `frontend/src/styles/_tokens.scss`. Reuse the shared components; never introduce new colours, gradients or layouts.
- **Exception (approved 5 Dec 2026, decision D14):** one public landing page at `/` (`frontend/src/app/features/public/`).
  It uses only the existing tokens, logo, icons, font and radii, with no new colours or gradients. It must not
  advertise a feature as available until that feature is implemented and tested.
- Fix the export bugs: the duplicated dashboard block, the mobile drawer instead of a hidden sidebar, the summary that must never be hidden, and the prefilled password.

## Working rules
- Work one phase at a time, and stop for review at the end of each phase.
- Do not install system-level software, download Playwright browsers, or change Windows or certificate trust without asking first.
- **Never commit, push or publish without explicit approval.**
  Since 5 Dec 2026 development is local-only: no Git or GitHub operations of any kind (including status, fetch,
  branch, remote or config changes, and GitHub API calls) until the user gives separate explicit authorization.
- Run the builds and tests before calling anything complete. Never fabricate results.
- After each work session, update `docs/progress-tracker.md`, `docs/requirements-traceability.md`, `docs/decisions.md` and `docs/ai-usage-log.md`.

## Commands
```powershell
# backend (from repo root)
dotnet build backend/Medora.slnx
dotnet test backend/Medora.slnx
dotnet tool run dotnet-ef migrations add <Name> --project backend/Medora.Api
dotnet run --project backend/Medora.Api --launch-profile https

# frontend
cd frontend; npm.cmd install; npm.cmd start      # http://localhost:4200, proxies /api to the backend
npm.cmd run build; npm.cmd test
```
