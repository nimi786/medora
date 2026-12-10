# Medora — Team Setup Guide (Windows)

This guide gets Medora running on **your own Windows PC** from a fresh clone. It is written for all three group
members (Y. Sukirthan, M. Nimalraj, R. Savithkumar). Each person gets their **own** database, encryption keys and demo
password. Nothing secret is shared through Git.

> **The most important rule.** Run every setup and start command in a **normal PowerShell window** or the
> **VS Code terminal**, never inside the Claude desktop app. The reason is in
> [section 7](#7-localdb-and-appdata-redirection-read-this-once).

---

## 1. Install the required software (once per PC)

You may need administrator rights to *install* these programs. You do **not** need them to set up or run Medora.

| Software | Version | Why | Install |
|---|---|---|---|
| **Git for Windows** | 2.4x or newer | Clone, branch, commit, push | https://git-scm.com/download/win, or `winget install --id Git.Git -e` |
| **.NET SDK** | **10.0.x** | Builds and runs the API, EF Core tool | https://dotnet.microsoft.com/download/dotnet/10.0 (choose *SDK*, x64), or `winget install --id Microsoft.DotNet.SDK.10 -e` |
| **Node.js** | **24 LTS** recommended | Angular 21 build and dev server | https://nodejs.org/en/download (pick **v24**, Windows Installer .msi). Angular 21 accepts `^20.19.0 \|\| ^22.12.0 \|\| >=24.0.0` (its `engines` field), and `setup.ps1` checks exactly that range. Avoid odd-numbered (non-LTS) versions such as 25. |
| **SQL Server 2019 Express LocalDB** | 15.0.x | Local database (`MedoraDev`, `MedoraTest`) | Download *SQL Server 2019 Express* from https://www.microsoft.com/sql-server/sql-server-downloads, run it, choose **Download Media → LocalDB**, then run `SqlLocalDB.msi`. (If you already have Visual Studio 2022 with *Data storage and processing*, LocalDB is already installed.) |
| **VS Code** (recommended) | any recent | Editor and terminal | https://code.visualstudio.com, plus the extensions *C# Dev Kit* and *Angular Language Service* |
| sqlcmd (optional) | any | Troubleshooting only | `winget install --id Microsoft.Sqlcmd -e` |

Close and reopen your terminal after installing, so the new commands are found. Then check:

```powershell
git --version
```
```powershell
dotnet --list-sdks
```
```powershell
node --version
```
```powershell
npm.cmd --version
```
```powershell
sqllocaldb info MSSQLLocalDB
```

You should see a `10.0.x` SDK, Node `v24.x`, and LocalDB version `15.0.x`. If the instance doesn't exist yet, the
setup script creates it.

> Always type **`npm.cmd`** and **`npx.cmd`**, never just `npm` or `npx`. Windows' default PowerShell policy blocks
> `npm.ps1`. Using `.cmd` avoids that without changing any setting.

## 2. PowerShell execution policy: choose one option

Windows ships PowerShell with the execution policy **Restricted**, which blocks *all* `.ps1` script files, including
`scripts\setup.ps1`. Check yours:

```powershell
Get-ExecutionPolicy -List
```

If every scope says `Undefined`, the effective policy is Restricted. The project never changes this for you. Each
member decides for their own PC:

- **Option T: temporary, this window only (recommended to start with).** It changes nothing permanently: no registry
  value and no Windows security setting. It applies only to the PowerShell window you type it in, and ends when you
  close that window. Answer `Y` when PowerShell asks you to confirm.
  ```powershell
  Set-ExecutionPolicy -Scope Process -ExecutionPolicy RemoteSigned
  ```
  Then, **in the same window**, run the scripts (`.\scripts\setup.ps1`, `.\scripts\start.ps1`, `.\scripts\stop.ps1`).
  Check it afterwards with `Get-ExecutionPolicy -List`: only the `Process` line shows `RemoteSigned`, and
  `CurrentUser`/`LocalMachine` are unchanged. A new window is back to Restricted, so repeat the command each time.
  If your organisation enforces a policy (`MachinePolicy`/`UserPolicy` not `Undefined`), this won't override it.
  Use Option B instead.
- **Option A: allow local scripts for your user account (permanent until you undo it).** Microsoft's documented setting for developers, no
  administrator rights, and easy to undo (`Set-ExecutionPolicy -Scope CurrentUser Undefined`):
  ```powershell
  Set-ExecutionPolicy -Scope CurrentUser RemoteSigned
  ```
  `RemoteSigned` runs scripts created on your PC, or cloned with Git. It still blocks unsigned scripts downloaded from
  the internet.
- **Option B: change nothing.** Skip the scripts and follow the [manual steps in section 5](#5-manual-setup-without-scripts).
  They do exactly the same thing, one command at a time.

> Clone the repository with **Git** (section 3). Don't download it as a ZIP: Windows marks files from ZIP downloads as
> "from the internet", and `RemoteSigned` then blocks the scripts.

## 3. Get the code

The official team repository is **public**: https://github.com/nimi786/medora (branch `main`). Anyone can clone it;
to push, the owner (`nimi786`) must add you under **Settings → Collaborators** and you accept the invitation.

Then set your own Git identity (once per PC; use **your** name and **your** GitHub email):
```powershell
git config --global user.name "Your Name"
```
```powershell
git config --global user.email "your-github-email@example.com"
```

Clone it. The first time, Git Credential Manager opens a browser window: choose **Sign in with your browser** and
authorise it. Never type a password or token into the terminal.
```powershell
New-Item -ItemType Directory -Force "$HOME\Development" | Out-Null
```
```powershell
cd "$HOME\Development"
```
```powershell
git clone https://github.com/nimi786/medora.git Medora
```
```powershell
cd Medora
```

Any folder works. Nothing in the project depends on a particular path. **Avoid** `Documents`, `Desktop` and OneDrive
folders: Windows *Controlled Folder Access* and OneDrive syncing can block Git or lock files there.

## 4. Set up and run with the scripts

From the repository folder, in a normal PowerShell or VS Code terminal:

```powershell
.\scripts\setup.ps1
```

Setup checks your software, starts LocalDB, restores the tools and packages (`dotnet tool restore`, `dotnet restore`,
`npm ci`), makes sure an HTTPS development certificate exists, asks you to **choose a demo password** (typed twice and
hidden), and creates the `MedoraDev` database with EF Core migrations. It is safe to run again at any time: it never
drops, resets or overwrites anything.

Built-in safety stops (nothing is changed when one of these happens):
- It runs inside an app that redirects AppData (for example Claude Desktop), or the check can't be completed.
- A `MedoraDev` or `MedoraTest` database file exists but isn't attached to LocalDB. Setup prints the backup and
  attach steps instead.
- Medora is running (port 7149 or 4200 in use).
- Node.js is outside Angular 21's supported range.

An existing demo password is kept. `-ResetDemoPassword` replaces only the stored value, and accounts already in your
database keep their old password, so you normally never need it.

Add `-RunTests` to also run the backend tests (separate `MedoraTest` database) and the frontend tests:

```powershell
.\scripts\setup.ps1 -RunTests
```

Start Medora:

```powershell
.\scripts\start.ps1
```

Two windows open, **Medora API** and **Medora Web**. When everything answers, your browser opens
http://localhost:4200. The first start takes 1–3 minutes, because Angular builds the app and the API creates your
encryption key and the demo data.

Sign in with a demo account from [`demo-guide.md`](demo-guide.md), for example `reception@medora.example`, using the demo
password you chose. Forgot it? Run:

```powershell
dotnet user-secrets list --project backend/Medora.Api
```

**API explorer (optional, Development only).** While the API runs, open https://localhost:7149/swagger. If the browser
shows a certificate warning, the development certificate is not trusted on your PC: accept the warning (trusting it
with `dotnet dev-certs https --trust` changes Windows certificate trust and is your own decision). Then:
1. Run `GET /api/auth/antiforgery`.
2. Run `POST /api/auth/login` with a demo account.
3. Try the endpoints. The page adds the antiforgery header for you.

Calls change your local `MedoraDev` data. The full API reference is
[`MEDORA_API_DOCUMENTATION.md`](MEDORA_API_DOCUMENTATION.md). No setup step is needed: the Swagger UI package is
restored with the other NuGet packages.

Stop Medora:

```powershell
.\scripts\stop.ps1
```

### Updating an existing installation (new code with new migrations)
After you receive new code, run `.\scripts\stop.ps1`, back up `MedoraDev` (section 6), then `.\scripts\setup.ps1`.
Setup applies only the migrations your database does not have yet (for example `RenameReceptionistRoleToAdmin` and
`AddOnlineConsultation`) and never drops data. If you forget, `start.ps1` warns *"MedoraDev is missing N database
migration(s)"* and `/status` shows **Degraded**.

The final application has three migrations, applied in order by `setup.ps1` on a fresh install:
`InitialSchema` → `RenameReceptionistRoleToAdmin` → `AddOnlineConsultation`.

`stop.ps1` stops only Medora's own processes:
- the two windows `start.ps1` opened, checked by process id, name, a random run id and the exact start time;
- any process on port 7149 or 4200 whose command line contains *this* repository's folder.

A copy of Medora in another folder, or any other program, is never stopped. LocalDB keeps running and shuts itself
down when idle.

## 5. Manual setup (without scripts)

These are the same steps the scripts run. Use them under Option B or if a script fails.

```powershell
sqllocaldb start MSSQLLocalDB
```
```powershell
dotnet tool restore
```
```powershell
dotnet restore backend/Medora.slnx
```
```powershell
npm.cmd ci --prefix frontend
```
```powershell
dotnet dev-certs https
```
Choose your own demo password: at least 8 characters, with upper case, lower case and a digit.
```powershell
dotnet user-secrets set DemoData:Password "<choose-a-password>" --project backend/Medora.Api
```
```powershell
dotnet tool run dotnet-ef database update --project backend/Medora.Api
```

Run (two terminals):
```powershell
dotnet run --project backend/Medora.Api --launch-profile https
```
```powershell
npm.cmd --prefix frontend start
```
Open http://localhost:4200. Stop with `Ctrl+C` in each terminal.

> `dotnet dev-certs https` only creates a certificate in your user certificate store. It does **not** trust it, and
> Medora doesn't need it trusted: the Angular dev proxy accepts it, so the browser only ever talks to
> http://localhost:4200. Don't run `--trust` unless your team decides to.

## 6. What gets created on your PC, and where

None of this is in the repository, and none of it may be committed or shared:

| Item | Location | Created by |
|---|---|---|
| `MedoraDev` database files | `%USERPROFILE%\MedoraDev.mdf` and `MedoraDev_log.ldf` (LocalDB's default folder) | `setup.ps1` (EF migrations) |
| `MedoraTest` database files | `%USERPROFILE%\MedoraTest.mdf` and `_log.ldf` | the first `dotnet test` run |
| LocalDB instance list (which databases exist) | `%LOCALAPPDATA%\Microsoft\Microsoft SQL Server Local DB\Instances\MSSQLLocalDB\master.mdf` | LocalDB |
| Data Protection **encryption keys** | `%LOCALAPPDATA%\Medora\keys\key-*.xml` | the API, on first start |
| Demo password (user-secrets) | `%APPDATA%\Microsoft\UserSecrets\medora-api-dev\secrets.json` | `setup.ps1` |
| HTTPS development certificate | Windows *Current User → Personal* certificate store | `setup.ps1` / `dotnet dev-certs` |
| Run state for `stop.ps1` | `<repo>\.medora-run\` (git-ignored) | `start.ps1` |

**Why each member has their own keys:** NIC numbers and clinical notes are encrypted with *your* key. That's correct
and intended. A database is only readable with the keys from the same PC, so never copy database files between
members without the matching key folder. Each member seeds their own fictional demo data instead.

### Safe backup (before applying new migrations, and before the demonstration)
A database backup is useless without the matching keys (NIC, clinical notes and meeting links would be unreadable),
so always back up **both**. Run `.\scripts\stop.ps1` first, then in a normal PowerShell window:

```powershell
$dir = "$env:USERPROFILE\MedoraBackup\$(Get-Date -Format yyyyMMdd-HHmm)"; New-Item -ItemType Directory -Force $dir | Out-Null
```
```powershell
$c = New-Object System.Data.SqlClient.SqlConnection 'Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=True'; $c.Open(); $q = $c.CreateCommand(); $q.CommandTimeout = 300; $q.CommandText = "BACKUP DATABASE [MedoraDev] TO DISK = N'$dir\MedoraDev.bak' WITH COPY_ONLY, INIT"; [void]$q.ExecuteNonQuery(); $c.Close()
```
```powershell
Copy-Item -Recurse "$env:LOCALAPPDATA\Medora\keys" "$dir\keys"
```
Optional, the demo password (user-secrets). You can also simply remember it, or set a new one later with
`dotnet user-secrets set` (existing demo accounts keep the password they were created with):
```powershell
Copy-Item -Recurse "$env:APPDATA\Microsoft\UserSecrets\medora-api-dev" "$dir\user-secrets"
```

`BACKUP … WITH COPY_ONLY` only reads the database; it changes nothing. Keep the backup folder on your own PC or
private storage. It contains encryption keys: **never** put it in the repository, a shared drive or a chat.
Restoring is a deliberate team decision (it replaces data), so it is not automated here.

## 7. LocalDB and AppData redirection (read this once)

**What happened (2 Dec 2026).** Medora was first set up from inside the **Claude desktop app**. The app is installed as
a *packaged* Windows app, and Windows silently redirects everything a packaged app, or a program it starts, writes
under `AppData` into a private folder:

```
%LOCALAPPDATA%\Packages\Claude_<id>\LocalCache\Local\...     (instead of %LOCALAPPDATA%\...)
%LOCALAPPDATA%\Packages\Claude_<id>\LocalCache\Roaming\...   (instead of %APPDATA%\...)
```

That private copy received the LocalDB instance list (which records that `MedoraDev` exists), the encryption key and
the user-secrets. The `.mdf` database files themselves were in `%USERPROFILE%`, which is *not* redirected. When the API
was later started from VS Code, it saw a LocalDB instance that had never heard of `MedoraDev`, and no demo password:

- `SQL Server error 4060: Cannot open database "MedoraDev" requested by the login`
- `Demo data not seeded: set the demo password…`
- reminder-service database errors

No data was lost. The files were re-attached from a normal terminal and the key and secret were copied to their
normal locations.

**The rule.** Run `setup.ps1`, `start.ps1`, `dotnet ef`, `dotnet run` and `dotnet test` only from a **normal
PowerShell window or the VS Code terminal**. Both scripts detect the redirection and refuse to run inside such an
app, with an explanation. AI assistants can still be used to *edit code*. Just don't let them create, migrate or
start the database or the API.

**How to recognise it.** `sqllocaldb info MSSQLLocalDB` shows the instance, but `sys.databases` has no `MedoraDev`,
while `%USERPROFILE%\MedoraDev.mdf` exists. `setup.ps1` detects exactly this case and stops, without overwriting
anything.

**How to recover (non-destructive).** Stop the API first, then run these in a normal terminal:

1. Back up the files:
   ```powershell
   New-Item -ItemType Directory -Force "$env:USERPROFILE\MedoraDbBackup"
   ```
   ```powershell
   Copy-Item "$env:USERPROFILE\MedoraDev.mdf","$env:USERPROFILE\MedoraDev_log.ldf" "$env:USERPROFILE\MedoraDbBackup\"
   ```
2. Attach the existing files to your real LocalDB instance:
   ```powershell
   sqlcmd -S "(localdb)\MSSQLLocalDB" -E -d master -Q "CREATE DATABASE MedoraDev ON (FILENAME='$env:USERPROFILE\MedoraDev.mdf'), (FILENAME='$env:USERPROFILE\MedoraDev_log.ldf') FOR ATTACH;"
   ```
3. Copy the original key from `%LOCALAPPDATA%\Packages\<app>\LocalCache\Local\Medora\keys\` into
   `%LOCALAPPDATA%\Medora\keys\`. Keep any newer key next to it.
4. Restore the demo password, either by copying `secrets.json` from `…\LocalCache\Roaming\Microsoft\UserSecrets\medora-api-dev\`
   or by running `.\scripts\setup.ps1 -ResetDemoPassword`. Existing demo accounts keep their original password.

## 8. Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `...\setup.ps1 cannot be loaded because running scripts is disabled` | Execution policy is Restricted. See section 2: Option T (this window only), Option A, or the manual steps. |
| `Could not verify that this terminal is free of AppData redirection` | The safety check couldn't run (for example `%LOCALAPPDATA%` isn't writable). Nothing was changed. Use a normal terminal as your own Windows user, or the manual steps. |
| `Found database files that are not attached to LocalDB` | Follow the printed steps: back up, then attach. See section 7. |
| `[STOPPED] This terminal is running inside a packaged Windows app` | You ran the script inside Claude Desktop (or a similar app). Use a normal terminal (section 7). |
| `Cannot open database "MedoraDev"` | The database isn't created or attached in *this* LocalDB instance. Run `.\scripts\setup.ps1` from a normal terminal; read its message if it finds an orphaned file. |
| `Demo data not seeded` warning | No demo password in user-secrets. Run `.\scripts\setup.ps1`. |
| Can't sign in with the demo password | Demo accounts keep the password they were created with. Use the password you chose the first time (`dotnet user-secrets list --project backend/Medora.Api`). |
| `MedoraDev is missing N database migration(s)` (from `start.ps1`), or `/status` says Degraded | You have new code but an older database. Run `.\scripts\stop.ps1`, back up `MedoraDev`, then `.\scripts\setup.ps1`. |
| Online consultation: "Join" says it is too early / the time has passed | Joining is allowed from 15 minutes before the start until 30 minutes after the end (Sri Lanka time). Book a slot that starts soon for a live test. |
| Online consultation: the meeting link is rejected | Only `https://` Zoom participant links on `zoom.us` (or a subdomain such as `us05web.zoom.us`) with a normal `/j/<meeting number>` path are accepted. |
| `Already in use: port 7149 / 4200` | Medora is already running. Run `.\scripts\stop.ps1`. |
| `npm ci` fails with `EPERM` / file locked | A `npm start` window is still running. Stop it and try again. |
| "The server could not be reached" in the app | The API window closed or crashed. Read its window, then run `start.ps1` again. |
| Encrypted fields show as unreadable or error | The database was created on another PC or with another key folder. Use your own database (section 6). |
| `ng build` keeps running after "Output location" | Known quirk on some PCs. The build has finished, so `Ctrl+C` is safe. |
| Browser warning when opening `https://localhost:7149` directly | Expected (the certificate isn't trusted). Use http://localhost:4200. |

## 9. Fresh-install verification checklist (each member, on their own PC)

Record the result in your pull request (see [`github-workflow.md`](github-workflow.md)). Use only fictional data.

1. [ ] Fresh `git clone` into a new folder (not `Documents`, not OneDrive).
2. [ ] `git status` shows a clean tree. `git ls-files | Select-String -Pattern '\.mdf$|\.ldf$|secrets\.json|key-.*\.xml'` prints nothing.
3. [ ] `.\scripts\setup.ps1 -RunTests` (or the manual steps) completes: backend tests and frontend tests pass.
4. [ ] `sqllocaldb info MSSQLLocalDB` shows version `15.0.x`. `Test-Path "$env:LOCALAPPDATA\Medora\keys"` becomes `True` after the first start.
5. [ ] `.\scripts\start.ps1` opens http://localhost:4200. http://localhost:4200/status (after signing in as any role) says **Healthy**, `MedoraDev`, compatibility level **150**, pending migrations **0**.
6. [ ] Sign in as `reception@medora.example`, `kasun.fernando@medora.example` and `nimal.raj@medora.example` with your demo password.
7. [ ] Register a new fictional patient → open http://localhost:4200/dev/mailbox → verify → sign in → book a slot later today → pay (simulated).
8. [ ] Admin: record payment / check in. Doctor: save notes and complete. Patient: sees Completed and the consultation summary.
8a. [ ] Landing page `/` shows **Book Online Consultation**. Book an **online** consultation; the doctor adds a Zoom participant link; patient and doctor see **Join Online Consultation** inside the join window; the Admin sees "Link added" but never the link, and has no Join or Check in for it.
9. [ ] Run `.\scripts\stop.ps1`, then `.\scripts\start.ps1` again: no duplicated demo data, and the earlier booking is still there.
10. [ ] `git status` is still clean: no database, key, secret or `.medora-run` file appears.
