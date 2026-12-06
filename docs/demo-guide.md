# Medora — Demonstration Guide (8 December 2026)

Everything shown here uses **fictional** people and data. Email, SMS and card payments are **simulated**, and the
screens say so.

## 1. Before the demo (5 minutes)

> **Quickest way:** in a normal PowerShell window or the VS Code terminal (**not** inside Claude Desktop), in the
> repository folder, run `.\scripts\start.ps1`, and run `.\scripts\stop.ps1` afterwards. The manual steps below do the same thing.
> First time on a PC? Follow [`team-setup-guide.md`](team-setup-guide.md) first.

1. Open two PowerShell windows (or VS Code terminals) in the folder where you cloned the repository.
2. **API** (window 1):
   ```powershell
   dotnet run --project backend/Medora.Api --launch-profile https
   ```
   Wait for `Application started`. On start-up the API seeds the demo accounts, schedules and appointments.
   This is idempotent, so running it again never duplicates anything.
3. **Web app** (window 2):
   ```powershell
   npm.cmd --prefix frontend start
   ```
   Open http://localhost:4200.
4. Check http://localhost:4200/status after signing in. It should say Healthy, `MedoraDev`, compatibility level 150.

### Demo password
All seeded demo accounts share one password. It is stored **outside Git**, in .NET user-secrets on this PC. To see it:
```powershell
dotnet user-secrets list --project backend/Medora.Api
```
To change it (before the first run on a new PC):
```powershell
dotnet user-secrets set DemoData:Password "<choose-a-password>" --project backend/Medora.Api
```
Changing the secret later does **not** change the passwords of accounts that already exist. Use "Forgot Password" for that.

## 2. Demo accounts (fictional, `@medora.example` is a reserved, non-deliverable domain)

| Role | Email | Notes |
|---|---|---|
| Receptionist | `reception@medora.example` | Dilani Jayasinghe |
| Doctor | `kasun.fernando@medora.example` | General Medicine, LKR 2,500 |
| Doctor | `shalini.perera@medora.example` | Cardiology, LKR 3,500 |
| Doctor | `arjun.kumar@medora.example` | Dermatology, LKR 3,000 |
| Doctor | `nadeesha.wijesinghe@medora.example` | Pediatrics, LKR 2,800 |
| Patient | `nimal.raj@medora.example` | Has a completed visit with notes and upcoming appointments |
| Patient | `amaya.silva@medora.example` | Has an upcoming dermatology appointment |

Doctor sessions: Mon–Fri 09:00–12:00 and 14:00–16:00, Sat 09:00–12:00, 30-minute slots (Asia/Colombo).

> Tip: sign each role in from a different browser profile (for example a normal window and a private window), so you can switch roles without signing out.

## 3. Demonstration script (≈12 minutes)

| # | Who | Steps | What it proves |
|---|---|---|---|
| 1 | New patient | **Create an Account** → fill the form → "Check your email" → **Open development mailbox** → **Verify my email address** → **Sign In** | Registration, server-assigned Patient role, real Identity email-confirmation token, simulated email |
| 2 | Patient | Try signing in *before* verifying (optional) → message "Please verify your email address…" | Confirmed email required |
| 3 | Patient | Dashboard → **Find Doctors** → filter "Cardiology" or pick a date → **Book Appointment** → choose a date tile and time → **Confirm Appointment** | Search, specialization/date filter, live slots, booking, MED reference |
| 4 | Patient | (optional) **Pay now (simulated)** → choose success or decline | Simulated LKR payment, no card fields |
| 5 | Patient + Receptionist | Before step 3 confirms, open the same doctor's booking page as the receptionist in a second window and select **the same time**. Confirm in the patient window first, then in the receptionist window → "This time slot was just booked by someone else" / "no longer available", and the slot list refreshes. (Booked slots are otherwise shown struck-through and cannot be selected.) | Double-booking prevention (DB constraint + serializable transaction) |
| 6 | Receptionist | **Dashboard** (today) → **Record payment** → **Check in** | Cash payment recording, check-in, doctor notified |
| 7 | Doctor | **Dashboard** → **Start consultation** → write notes → **Save notes** → **Complete appointment** | Authorized medical records (encrypted), completion |
| 8 | Patient | **My Appointments → History** → status *Completed*, *Paid* → **Consultation summary**; **Notifications** | Status updates and notifications |
| 9 | Receptionist / Doctor | **Reports** (date range, CSV download) | Database-driven reports; doctor sees only their own data, payments are receptionist-only |
| 10 | Any | Patient opens `/reception/dashboard` → redirected; API returns 403 for staff data. Receptionist cannot open medical notes. | Role-based authorization on the server |
| 11 | Receptionist | **Doctors → Add doctor** → invitation in the dev mailbox → open the link in a private window → set password → sign in as the new doctor | Secure staff onboarding (single-use invitation token) |
| 12 | Receptionist | **Patients → Deactivate** a patient who is signed in elsewhere → that session is signed out on its next action | Deactivated accounts lose access immediately |

Check-in only works **on the appointment day**, so for step 6 book a slot *later today* in step 3 (or use reception to book one).

## 4. Talking points for the viva
- **Double booking:** each appointment owns 15-minute "time blocks" with a unique index per doctor and per patient. SQL Server itself rejects any overlap, even when two people click at the same moment (tested with 8 parallel requests: exactly one wins).
- **Security:** HttpOnly + Secure + SameSite=Strict cookie; antiforgery token checked on every POST/PUT/DELETE; lockout after 5 failures; the security stamp is validated on every request (deactivation and password reset revoke sessions); medical notes and NIC are encrypted with ASP.NET Data Protection (keys outside the repo); every medical-record access is audited.
- **Honest simulation:** email/SMS go to a database log (tokens are never stored there) and an in-memory development mailbox that exists only in Development on localhost. Payments use a clearly labelled simulated gateway.
