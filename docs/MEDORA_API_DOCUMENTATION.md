# MEDORA Smart Clinic Appointment System — API Documentation

**Medora – "Be Healthy, Be Happy"** · Client: Ganesa Meds (Pvt) Ltd · OUSL EEY4189 Software Design in Group (Group 77)

| Document item | Value |
|---|---|
| API version | 1.0 (routes are not versioned; everything is under `/api`) |
| Document date | 10 December 2026 |
| Source of truth | The source code in `backend/Medora.Api` (Minimal APIs). The endpoint reference in section C and the data models in section H are generated from the OpenAPI document that the running code produces, so they match the code |
| Live, interactive version | Swagger UI at https://localhost:7149/swagger (Development environment only) |
| Machine-readable version | OpenAPI 3.1 document at https://localhost:7149/openapi/v1.json (Development environment only) |
| Endpoints | **62 application endpoints** in OpenAPI + **1 development-only endpoint** (`GET /api/dev/mailbox`), **63 in total** |

> **Academic prototype, local only.** Medora runs on a developer PC (ASP.NET Core + SQL Server LocalDB + Angular dev server).
> It is not deployed anywhere: publishing the source code on GitHub is not a deployment, and no production URL exists.
> Payments, email and SMS are **simulated**. Online consultation uses **external Zoom meeting links only** (no Zoom API, SDK or
> credentials). All names, emails, phone numbers, NICs and links in this document are **fictional**.

## Contents
- [A. API overview](#a-api-overview)
- [B. Endpoint summary table](#b-endpoint-summary-table)
- [C. Detailed endpoint reference](#c-detailed-endpoint-reference)
- [D. MEDORA business rules](#d-medora-business-rules)
- [E. URLs and environment configuration](#e-urls-and-environment-configuration)
- [F. Using Swagger UI with cookie authentication and antiforgery](#f-using-swagger-ui-with-cookie-authentication-and-antiforgery)
- [G. Angular frontend integration guide](#g-angular-frontend-integration-guide)
- [H. Data models](#h-data-models)
- [I. Verification status, exclusions and limitations](#i-verification-status-exclusions-and-limitations)

---

## A. API overview

### A.1 Introduction
The Medora API is the backend of a clinic appointment system with exactly three roles: **Patient**, **Doctor** and **Admin**
(Admin is the former Receptionist role, renamed by decision D15. It keeps exactly the Receptionist permissions and is **not** a
superuser). Patients register themselves, find doctors and book in-person or online consultations. Doctors manage their
schedule and leave, write consultation notes and run online consultations. Admins run the front desk: they invite doctors,
register walk-in patients, check patients in, record cash payments and view reports.

### A.2 Backend architecture
- **One ASP.NET Core 10 Web API project** (`backend/Medora.Api`) built with **Minimal APIs**. There are no MVC controllers.
  Endpoints are grouped by feature in `Features/*/…Endpoints.cs`. Each file has a `Map…Endpoints(this RouteGroupBuilder api)`
  extension method that `Program.cs` registers under the route group `/api`.
- **Request pipeline (in order):**
  1. Exception handler and status-code pages, both returning RFC 9457 ProblemDetails.
  2. HTTPS redirection.
  3. Security headers.
  4. Swagger UI (Development only).
  5. Authentication.
  6. Rate limiter.
  7. Authorization.
  8. A route-group **endpoint filter** that validates the antiforgery token on every POST, PUT, PATCH or DELETE under `/api`.
- **Data:** EF Core 10 with SQL Server LocalDB 2019 (compatibility level 150). `MedoraDbContext` extends `IdentityDbContext`.
  Double booking is prevented by **serializable transactions** plus **unique indexes on 15-minute time blocks** (doctor and
  patient). Doctor sessions and leave periods cannot overlap: this is checked in validation and by database triggers.
- **Services:**
  - `SlotService`: slots and availability.
  - `NotificationService`: in-app notifications.
  - `AuditService`: the audit log.
  - `ReminderService`: a background service that sends reminders 24 h and 2 h before an appointment.
  - `SimulatedEmailSender` and `SimulatedSmsSender`: write to a database message log; nothing is really sent.
  - `DevMailbox`: an in-memory mailbox, Development only.
- **Encryption:** ASP.NET Core Data Protection encrypts sensitive columns: the patient NIC, the medical-record complaint,
  diagnosis, treatment, prescription and notes, and the Zoom meeting link. The keys are stored **outside the repository** in
  `%LOCALAPPDATA%\Medora\keys`.

### A.3 Technology stack
| Layer | Technology |
|---|---|
| API | C#, .NET 10 (SDK 10.0.404 on the development PC), ASP.NET Core 10 Minimal APIs |
| Data | Entity Framework Core 10.0.15, SQL Server 2019 LocalDB (`MedoraDev` for development, `MedoraTest` for integration tests) |
| Identity and security | ASP.NET Core Identity (cookie authentication), role-based policies, antiforgery, Data Protection, fixed-window rate limiter |
| API description | `Microsoft.AspNetCore.OpenApi` 10.0.15 (OpenAPI 3.1 document) + `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1 (the UI only) |
| Tests | xUnit 2.9.3 + `Microsoft.AspNetCore.Mvc.Testing` (WebApplicationFactory) against the real API |
| Frontend | Angular 21, TypeScript, SCSS, NG-ZORRO 21, `HttpClient` with `withFetch()` and `withXsrfConfiguration` |

### A.4 API conventions
- **Base path:** every application endpoint starts with `/api`. Routes are lower-case, use nouns, and use action sub-resources
  for state changes (for example `POST /api/appointments/{id}/cancel`).
- **HTTP methods:**
  - `GET` reads data and never changes it, except that reading medical data or meeting links writes an audit row.
  - `POST` creates a resource or performs an action.
  - `PUT` replaces a resource.
  - `DELETE` removes a resource.
  - `PATCH` is not used.
- **Identifiers:**
  - Domain records (appointments, patients, doctors, leave, specializations) use `int` IDs.
  - Notifications and messages use 64-bit integers.
  - User accounts use a **GUID** (`userId`), used only by the account activate/deactivate endpoints and by invitation and
    verification links.
- **Status codes:**
  - `200` returns data.
  - `201` means created, with a `Location` header.
  - `202` means accepted (generic replies that prevent account enumeration).
  - `204` means no content.
  - `400` means a validation, antiforgery or malformed request.
  - `401` means not signed in.
  - `402` means the simulated payment was declined.
  - `403` means a forbidden role or ownership.
  - `404` means not found **or not visible to you**: other users' appointments are hidden, not reported as forbidden.
  - `409` means a business-rule conflict.
  - `423` means the account is locked.
  - `429` means rate limited.
  - `503` means the database is unavailable (health endpoint).
- **Time zone:** clinic times are **Asia/Colombo (+05:30)**. Appointment times are stored as `datetimeoffset`; audit timestamps are UTC.

### A.5 JSON serialization conventions
- **Format:** System.Text.Json with the ASP.NET Core **web defaults**.
- **Property names:** **camelCase** (`startAt`, `consultationType`). Property names in requests are matched case-insensitively.
- **Nulls:** `null` values **are included** in responses (properties are never omitted).
- **Enumerations:** responses send them as **strings** (`"status": "Confirmed"`), because the DTOs convert them. Requests
  send `consultationType` as the string `InPerson` or `Online`, and `dayOfWeek` as the **integer** 0–6 (0 = Sunday).
- **Dates and times:**
  - `DateTimeOffset` values are ISO 8601 with an offset, for example `"2026-12-15T09:30:00+05:30"`.
  - `DateOnly` values are `"yyyy-MM-dd"`.
  - Session times are `"HH:mm"` strings.
  - `DateTime` fields whose names end in `Utc` (for example `updatedAtUtc`) are UTC values, written **without** a zone suffix.
- **Money:** JSON numbers in **LKR** (for example `2500.00`).
- **Numbers:** clients should send real JSON numbers. The web defaults also *accept* numbers written as strings, but the API
  always writes real numbers.

### A.6 Authentication approach
Medora uses **ASP.NET Core Identity cookie authentication. There is no JWT and no bearer token.**

| Setting | Value (from `Program.cs`) |
|---|---|
| Cookie name | `Medora.Auth` |
| Flags | `HttpOnly`, `Secure` (HTTPS only), `SameSite=Strict` |
| Lifetime | 8 hours, sliding. `rememberMe: true` makes the cookie persistent |
| Not signed in / wrong role | `401` / `403` status codes (never redirects to a login page) |
| Session revocation | The security stamp and the account's `IsActive` flag are checked on **every request**: deactivation, password reset or a password change elsewhere ends existing sessions immediately |
| Password policy | At least 8 characters, with an uppercase letter, a lowercase letter and a digit |
| Lockout | 5 failed sign-ins lock the account for 15 minutes (`423`) |
| Email verification | Required before a patient can sign in (`403`, `code: "email_not_confirmed"`) |
| Rate limit | 10 requests per minute per client IP on register, confirm-email, resend-verification, login, forgot-password, reset-password and accept-invitation (`429`) |

JavaScript **cannot read** the authentication cookie, and must not try to. The Angular app and Swagger UI never handle it: the
browser sends it automatically on same-origin requests.

### A.7 Authorization rules
- **Fallback policy:** every endpoint requires a signed-in user unless it is explicitly anonymous.
- **Policies:** `PatientOnly`, `DoctorOnly`, `AdminOnly` and `Staff` (Doctor or Admin). Some endpoints use inline role
  lists, for example Patient or Admin.
- **Resource ownership** is checked in the handlers on the server:

| Rule | Where it applies |
|---|---|
| Patients see and change only **their own** appointments; doctors see only **their own**; Admin sees all | All appointment endpoints (`VisibleTo`). Others' records return `404` |
| Doctors manage only **their own** schedule, leave and profile; Admin manages any doctor | Sessions, leave, `PUT /api/doctors/{id}` (`403` otherwise) |
| Doctors see only patients who have (or had) an appointment with them | `GET /api/patients`, `GET /api/patients/{id}`, patient history |
| Medical records: the appointment's **patient** (clinical summary, never private notes) and **doctor** only. **Admin has no access** | `GET/PUT /api/appointments/{id}/medical-record` |
| Private notes are returned only to the doctor who wrote them (D21) | Patient history |
| Meeting link URL: returned only to the **assigned doctor**; Admin may set or remove it but never reads it back or joins | Meeting-link endpoints, join |
| Payment figures in reports: Admin only | `GET /api/reports/summary` (`payments` is `null` for doctors) |
| Admin cannot change their own status or other Admin accounts | Activate/deactivate |
| Patients can never choose a role | Registration (the server always assigns Patient) |

### A.8 Antiforgery requirements
1. `GET /api/auth/antiforgery` sets two cookies:
   - `Medora.Antiforgery`: HttpOnly; the browser keeps it.
   - `XSRF-TOKEN`: readable by JavaScript on purpose.
2. Every **POST, PUT, PATCH and DELETE** under `/api`, **including anonymous ones such as login and register**, must send the
   header `X-XSRF-TOKEN: <XSRF-TOKEN cookie value>`. The server validates it in an endpoint filter.
3. The token is bound to the signed-in identity:
   - **login** and **logout** issue a fresh `XSRF-TOKEN` automatically;
   - always read the cookie at request time, never cache it.
4. If the token is missing or wrong, the request fails with `400`:
   `{ "title": "Missing or invalid antiforgery token. Refresh the page and try again.", "status": 400, "code": "antiforgery", … }`.
   The Angular interceptor reacts by fetching a new token and retrying once.

### A.9 Environment information
| Environment | Use | OpenAPI / Swagger UI | Database |
|---|---|---|---|
| `Development` | Local development and the demonstration (`launchSettings.json` profiles `https` and `http`) | **Enabled** | `MedoraDev` (LocalDB) |
| `Testing` | Automated integration tests (`MedoraApiFactory`) | Disabled | `MedoraTest` (LocalDB) |
| `Production` / any other | Not deployed (no production configuration exists) | **Disabled** (not mapped; requests do not return the UI or the document) | — |

### A.10 Error response format
All errors are **ProblemDetails** (`application/problem+json`, RFC 9457). Business errors carry a user-facing `title`; some
also carry a machine-readable `code`.

**Business-rule error** (`409`):
```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "This time slot is no longer available. Please choose another time.",
  "status": 409,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```
**Validation error** (`400`). The keys are camelCase field names; Identity password errors are grouped under `password`
and other Identity errors under `general`:
```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": { "email": ["The Email field is not a valid e-mail address."], "password": ["Passwords must have at least one uppercase ('A'-'Z')."] },
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```
**Error with a code:**
```json
{ "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10", "title": "You can join from Tuesday, 15 December 2026 at 09:15 AM (Sri Lanka time).", "status": 409, "code": "join_not_open", "opensAt": "2026-12-15T09:15:00+05:30", "closesAt": "2026-12-15T10:30:00+05:30", "traceId": "00-…-00" }
```
The codes in use are:
- `antiforgery`
- `email_not_confirmed`
- `account_deactivated`
- `online_unavailable`
- `join_not_open`
- `join_closed`
- `no_link`

`401` and `403` responses produced by the authentication layer (not signed in, or wrong role) are written by the
status-code-pages middleware: a ProblemDetails with only `type`, `title`, `status` and `traceId`. Check the
**status code**, not the text.

### A.11 Response headers on every response
- `X-Content-Type-Options: nosniff`
- `X-Frame-Options: DENY`
- `Referrer-Policy: no-referrer`
- `Cache-Control: no-store`

The only allowed host is `localhost`.

---

## B. Endpoint summary table

62 application endpoints are described in OpenAPI and in this document. The development-only mailbox (row 63)
is documented here but deliberately excluded from OpenAPI (see [I.2](#i2-intentional-exclusions)). "Cookie session" means
the `Medora.Auth` cookie from `POST /api/auth/login`. Every POST/PUT/DELETE also needs the `X-XSRF-TOKEN` header.

| No. | Module | API Name | HTTP Method | Endpoint URL | Authentication | Allowed Roles |
|---|---|---|---|---|---|---|
| 1 | Authentication and Authorization | [Issue the antiforgery (XSRF) token](#1-get-apiauthantiforgery) | GET | `/api/auth/antiforgery` | Anonymous | Anyone (anonymous) |
| 2 | Authentication and Authorization | [Register a new patient account](#2-post-apiauthregister) | POST | `/api/auth/register` | Anonymous | Anyone (anonymous) |
| 3 | Authentication and Authorization | [Verify an email address](#3-post-apiauthconfirm-email) | POST | `/api/auth/confirm-email` | Anonymous | Anyone (anonymous) |
| 4 | Authentication and Authorization | [Resend the verification email](#4-post-apiauthresend-verification) | POST | `/api/auth/resend-verification` | Anonymous | Anyone (anonymous) |
| 5 | Authentication and Authorization | [Sign in](#5-post-apiauthlogin) | POST | `/api/auth/login` | Anonymous | Anyone (anonymous) |
| 6 | Authentication and Authorization | [Sign out](#6-post-apiauthlogout) | POST | `/api/auth/logout` | Anonymous | Anyone (anonymous) |
| 7 | Authentication and Authorization | [Get the signed-in user](#7-get-apiauthme) | GET | `/api/auth/me` | Cookie session | Any signed-in user |
| 8 | Authentication and Authorization | [Request a password reset email](#8-post-apiauthforgot-password) | POST | `/api/auth/forgot-password` | Anonymous | Anyone (anonymous) |
| 9 | Authentication and Authorization | [Reset the password with a reset token](#9-post-apiauthreset-password) | POST | `/api/auth/reset-password` | Anonymous | Anyone (anonymous) |
| 10 | Authentication and Authorization | [Change the signed-in user's password](#10-post-apiauthchange-password) | POST | `/api/auth/change-password` | Cookie session | Any signed-in user |
| 11 | User Profile Management | [Get my doctor profile](#11-get-apidoctorsme) | GET | `/api/doctors/me` | Cookie session | Doctor |
| 12 | User Profile Management | [Get my patient profile](#12-get-apipatientsme) | GET | `/api/patients/me` | Cookie session | Patient |
| 13 | User Profile Management | [Update my patient profile](#13-put-apipatientsme) | PUT | `/api/patients/me` | Cookie session | Patient |
| 14 | User Account Management | [Deactivate a user account](#14-post-apiusersuseriddeactivate) | POST | `/api/users/{userId}/deactivate` | Cookie session | Admin |
| 15 | User Account Management | [Reactivate a user account](#15-post-apiusersuseridactivate) | POST | `/api/users/{userId}/activate` | Cookie session | Admin |
| 16 | Clinic Features and Public APIs | [Get public clinic feature switches](#16-get-apiclinicfeatures) | GET | `/api/clinic/features` | Anonymous | Anyone (anonymous) |
| 17 | Patient Management | [Search patients](#17-get-apipatients) | GET | `/api/patients` | Cookie session | Doctor, Admin |
| 18 | Patient Management | [Register a walk-in patient](#18-post-apipatients) | POST | `/api/patients` | Cookie session | Admin |
| 19 | Patient Management | [Get a patient](#19-get-apipatientsid) | GET | `/api/patients/{id}` | Cookie session | Doctor, Admin |
| 20 | Patient Management | [Update a patient](#20-put-apipatientsid) | PUT | `/api/patients/{id}` | Cookie session | Admin |
| 21 | Doctor Management | [List specializations](#21-get-apispecializations) | GET | `/api/specializations` | Cookie session | Any signed-in user |
| 22 | Doctor Management | [Search doctors](#22-get-apidoctors) | GET | `/api/doctors` | Cookie session | Any signed-in user |
| 23 | Doctor Management | [Get a doctor](#23-get-apidoctorsid) | GET | `/api/doctors/{id}` | Cookie session | Any signed-in user |
| 24 | Doctor Management | [Update a doctor profile](#24-put-apidoctorsid) | PUT | `/api/doctors/{id}` | Cookie session | Doctor, Admin |
| 25 | Doctor Invitation and Activation | [Activate an invited doctor account](#25-post-apiauthaccept-invitation) | POST | `/api/auth/accept-invitation` | Anonymous | Anyone (anonymous) |
| 26 | Doctor Invitation and Activation | [Create a doctor account and send an invitation](#26-post-apidoctorsinvitations) | POST | `/api/doctors/invitations` | Cookie session | Admin |
| 27 | Doctor Invitation and Activation | [Resend a doctor invitation](#27-post-apidoctorsidinvitationsresend) | POST | `/api/doctors/{id}/invitations/resend` | Cookie session | Admin |
| 28 | Doctor Schedule and Availability | [Get a doctor's time slots for a day](#28-get-apidoctorsidslots) | GET | `/api/doctors/{id}/slots` | Cookie session | Any signed-in user |
| 29 | Doctor Schedule and Availability | [Get a doctor's weekly sessions](#29-get-apidoctorsidsessions) | GET | `/api/doctors/{id}/sessions` | Cookie session | Any signed-in user |
| 30 | Doctor Schedule and Availability | [Replace a doctor's weekly sessions](#30-put-apidoctorsidsessions) | PUT | `/api/doctors/{id}/sessions` | Cookie session | Doctor, Admin |
| 31 | Doctor Leave Management | [Get a doctor's leave periods](#31-get-apidoctorsidleaves) | GET | `/api/doctors/{id}/leaves` | Cookie session | Doctor, Admin |
| 32 | Doctor Leave Management | [Add a leave period](#32-post-apidoctorsidleaves) | POST | `/api/doctors/{id}/leaves` | Cookie session | Doctor, Admin |
| 33 | Doctor Leave Management | [Delete a leave period](#33-delete-apidoctorsidleavesleaveid) | DELETE | `/api/doctors/{id}/leaves/{leaveId}` | Cookie session | Doctor, Admin |
| 34 | Appointment Management | [List appointments](#34-get-apiappointments) | GET | `/api/appointments` | Cookie session | Any signed-in user |
| 35 | Appointment Management | [Book an appointment](#35-post-apiappointments) | POST | `/api/appointments` | Cookie session | Patient, Admin |
| 36 | Appointment Management | [Get an appointment](#36-get-apiappointmentsid) | GET | `/api/appointments/{id}` | Cookie session | Any signed-in user |
| 37 | Appointment Management | [Cancel an appointment](#37-post-apiappointmentsidcancel) | POST | `/api/appointments/{id}/cancel` | Cookie session | Patient, Admin |
| 38 | Appointment Management | [Reschedule an appointment](#38-post-apiappointmentsidreschedule) | POST | `/api/appointments/{id}/reschedule` | Cookie session | Patient, Admin |
| 39 | Appointment Management | [Mark an appointment as no-show](#39-post-apiappointmentsidno-show) | POST | `/api/appointments/{id}/no-show` | Cookie session | Doctor, Admin |
| 40 | Appointment Management | [Complete a consultation](#40-post-apiappointmentsidcomplete) | POST | `/api/appointments/{id}/complete` | Cookie session | Doctor |
| 41 | Appointment Management | [Send a reminder now](#41-post-apiappointmentsidreminders) | POST | `/api/appointments/{id}/reminders` | Cookie session | Admin |
| 42 | Patient Check-in | [Check in a patient](#42-post-apiappointmentsidcheck-in) | POST | `/api/appointments/{id}/check-in` | Cookie session | Admin |
| 43 | Payment Management | [Make a SIMULATED card payment](#43-post-apiappointmentsidpaymentssimulated) | POST | `/api/appointments/{id}/payments/simulated` | Cookie session | Patient |
| 44 | Payment Management | [Record a cash payment](#44-post-apiappointmentsidpaymentscash) | POST | `/api/appointments/{id}/payments/cash` | Cookie session | Admin |
| 45 | Medical Records Management | [Get a patient's medical history](#45-get-apipatientspatientidhistory) | GET | `/api/patients/{patientId}/history` | Cookie session | Doctor |
| 46 | Medical Records Management | [Get the consultation notes of an appointment](#46-get-apiappointmentsidmedical-record) | GET | `/api/appointments/{id}/medical-record` | Cookie session | Patient, Doctor |
| 47 | Medical Records Management | [Save the consultation notes](#47-put-apiappointmentsidmedical-record) | PUT | `/api/appointments/{id}/medical-record` | Cookie session | Doctor |
| 48 | Online Video Consultation | [Join an online consultation](#48-post-apiappointmentsidjoin) | POST | `/api/appointments/{id}/join` | Cookie session | Patient, Doctor |
| 49 | Meeting Link Management | [Get meeting-link details](#49-get-apiappointmentsidmeeting-link) | GET | `/api/appointments/{id}/meeting-link` | Cookie session | Doctor, Admin |
| 50 | Meeting Link Management | [Add or replace the Zoom meeting link](#50-put-apiappointmentsidmeeting-link) | PUT | `/api/appointments/{id}/meeting-link` | Cookie session | Doctor, Admin |
| 51 | Meeting Link Management | [Remove the meeting link](#51-delete-apiappointmentsidmeeting-link) | DELETE | `/api/appointments/{id}/meeting-link` | Cookie session | Doctor, Admin |
| 52 | Notification Management | [List my notifications](#52-get-apinotifications) | GET | `/api/notifications` | Cookie session | Any signed-in user |
| 53 | Notification Management | [Count my unread notifications](#53-get-apinotificationsunread-count) | GET | `/api/notifications/unread-count` | Cookie session | Any signed-in user |
| 54 | Notification Management | [Mark a notification as read](#54-post-apinotificationsidread) | POST | `/api/notifications/{id}/read` | Cookie session | Any signed-in user |
| 55 | Notification Management | [Mark all my notifications as read](#55-post-apinotificationsread-all) | POST | `/api/notifications/read-all` | Cookie session | Any signed-in user |
| 56 | Simulated Email and SMS | [List simulated email and SMS messages](#56-get-apimessages) | GET | `/api/messages` | Cookie session | Admin |
| 57 | Dashboard and Reporting | [Get the patient dashboard](#57-get-apidashboardpatient) | GET | `/api/dashboard/patient` | Cookie session | Patient |
| 58 | Dashboard and Reporting | [Get the doctor dashboard](#58-get-apidashboarddoctor) | GET | `/api/dashboard/doctor` | Cookie session | Doctor |
| 59 | Dashboard and Reporting | [Get the Admin dashboard](#59-get-apidashboardadmin) | GET | `/api/dashboard/admin` | Cookie session | Admin |
| 60 | Dashboard and Reporting | [Get the report summary](#60-get-apireportssummary) | GET | `/api/reports/summary` | Cookie session | Doctor, Admin |
| 61 | CSV Export | [Export appointments as CSV](#61-get-apireportsappointmentscsv) | GET | `/api/reports/appointments.csv` | Cookie session | Doctor, Admin |
| 62 | System Health | [Get service and database health](#62-get-apihealth) | GET | `/api/health` | Anonymous | Anyone (anonymous) |
| 63 | Development Mailbox ⚠ dev only | [Development mailbox (simulated emails)](#dev-mailbox) | GET | `/api/dev/mailbox` | Anonymous (loopback only) | Local machine only – Development only |

**Endpoints per module**

| # | Module | Endpoints |
|---|---|---|
| 1 | Authentication and Authorization | 10 |
| 2 | User Profile Management | 3 |
| 3 | User Account Management | 2 |
| 4 | Clinic Features and Public APIs | 1 |
| 5 | Patient Management | 4 |
| 6 | Doctor Management | 4 |
| 7 | Doctor Invitation and Activation | 3 |
| 8 | Doctor Schedule and Availability | 3 |
| 9 | Doctor Leave Management | 3 |
| 10 | Appointment Management | 8 |
| 11 | Patient Check-in | 1 |
| 12 | Payment Management | 2 |
| 13 | Medical Records Management | 3 |
| 14 | Online Video Consultation | 1 |
| 15 | Meeting Link Management | 3 |
| 16 | Notification Management | 4 |
| 17 | Simulated Email and SMS | 1 |
| 18 | Dashboard and Reporting | 4 |
| 19 | CSV Export | 1 |
| 20 | System Health | 1 |
| 21 | Development Mailbox (development only, not in OpenAPI) | 1 |
| | **Total** | **63** (62 in OpenAPI) |

Two requested module names have **no separate endpoints**:
- **Walk-in appointments** use `POST /api/patients` (register the walk-in patient) followed by `POST /api/appointments` with
  `patientId` (booked by an Admin, channel `Reception`).
- **CSV export** and **Simulated email and SMS** each have one endpoint.

---

## C. Detailed endpoint reference

Every entry below was generated from the OpenAPI document of the current code. The example URLs use the direct backend
address `https://localhost:7149`. Through the Angular dev server, use the **same path** on `http://localhost:4200`
(for example `/api/appointments`). See [E.2](#e2-direct-backend-urls-versus-angular-proxy-paths).

Response codes that apply to many endpoints:
- `400` antiforgery (every POST/PUT/DELETE);
- `401` (every protected endpoint);
- `403` for a wrong role (every role-restricted endpoint);
- `429` (rate-limited endpoints).

They are included in each table.

### C.1 Authentication and Authorization

Antiforgery token, patient self-registration, email verification, sign-in/out, password reset and change. Cookie authentication (ASP.NET Core Identity), not JWT.


#### <a id="1-get-apiauthantiforgery"></a>1. Issue the antiforgery (XSRF) token

| Item | Value |
|---|---|
| Module | Authentication and Authorization |
| HTTP method | `GET` |
| Relative path | `/api/auth/antiforgery` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/auth/antiforgery` |
| Authentication | Not required |
| Allowed roles | Anyone (anonymous) |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Auth/AuthEndpoints.cs` |

**Purpose.** Sets the `Medora.Antiforgery` cookie (HttpOnly) and the readable `XSRF-TOKEN` cookie. Send the `XSRF-TOKEN` value in the `X-XSRF-TOKEN` header of every POST, PUT, PATCH or DELETE request. Call this first in a new browser session. Login and logout issue a fresh token automatically.

**Parameters:** none.

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 204 | Cookies set. No response body. | none |

**Successful response:** `204 No Content` (empty body).


#### <a id="2-post-apiauthregister"></a>2. Register a new patient account

| Item | Value |
|---|---|
| Module | Authentication and Authorization |
| HTTP method | `POST` |
| Relative path | `/api/auth/register` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/auth/register` |
| Authentication | Not required |
| Allowed roles | Anyone (anonymous) |
| Ownership / extra rules | Password policy: at least 8 characters with an uppercase letter, a lowercase letter and a digit. The account cannot sign in until the email is verified. Rate-limited per client IP. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Auth/AuthEndpoints.cs` |

**Purpose.** Creates a Patient account (the role is always assigned by the server; the request has no role field) and sends a SIMULATED verification email. Returns the same generic 202 response whether or not the email is already registered, to prevent account enumeration.

**Parameters:** none.

**Request body** (`application/json`, schema `RegisterRequest` — see [Data models](#h-data-models))

```json
{
  "firstName": "Nimal",
  "lastName": "Perera",
  "email": "nimal.perera@example.com",
  "phone": "0771234567",
  "password": "Example-Pass-123"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 202 | Accepted (generic message). | `application/json` `MessageResponse` |
| 400 | Validation failed, or the password breaks the password policy (`errors.password`). Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 429 | Too many requests from this client IP. Try again in a minute. | none |

**Successful response example** (202)

```json
{
  "message": "If the details are valid, we have sent an email with the next steps."
}
```


#### <a id="3-post-apiauthconfirm-email"></a>3. Verify an email address

| Item | Value |
|---|---|
| Module | Authentication and Authorization |
| HTTP method | `POST` |
| Relative path | `/api/auth/confirm-email` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/auth/confirm-email` |
| Authentication | Not required |
| Allowed roles | Anyone (anonymous) |
| Ownership / extra rules | Rate-limited per client IP. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Auth/AuthEndpoints.cs` |

**Purpose.** Confirms the email address with the `userId` and `token` from the verification link.

**Parameters:** none.

**Request body** (`application/json`, schema `ConfirmEmailRequest` — see [Data models](#h-data-models))

```json
{
  "userId": "3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55",
  "token": "Q2ZESjhGRXhhbXBsZVRva2Vu"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Verified, or already verified. | `application/json` `MessageResponse` |
| 400 | Validation failed (`errors` lists the messages per field). Or: The link is invalid or has expired. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 429 | Too many requests from this client IP. Try again in a minute. | none |

**Successful response example** (200)

```json
{
  "message": "Your email has been verified. You can now sign in."
}
```


#### <a id="4-post-apiauthresend-verification"></a>4. Resend the verification email

| Item | Value |
|---|---|
| Module | Authentication and Authorization |
| HTTP method | `POST` |
| Relative path | `/api/auth/resend-verification` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/auth/resend-verification` |
| Authentication | Not required |
| Allowed roles | Anyone (anonymous) |
| Ownership / extra rules | Repeated requests within the cool-down period (default 60 s) are silently ignored. Rate-limited per client IP. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Auth/AuthEndpoints.cs` |

**Purpose.** Sends a new SIMULATED verification email if the account exists and is not yet verified. Always returns the same generic 202 response.

**Parameters:** none.

**Request body** (`application/json`, schema `EmailRequest` — see [Data models](#h-data-models))

```json
{
  "email": "nimal.perera@example.com"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 202 | Accepted (generic message). | `application/json` `MessageResponse` |
| 400 | Validation failed (`errors` lists the messages per field). Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 429 | Too many requests from this client IP. Try again in a minute. | none |

**Successful response example** (202)

```json
{
  "message": "If the details are valid, we have sent an email with the next steps."
}
```


#### <a id="5-post-apiauthlogin"></a>5. Sign in

| Item | Value |
|---|---|
| Module | Authentication and Authorization |
| HTTP method | `POST` |
| Relative path | `/api/auth/login` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/auth/login` |
| Authentication | Not required |
| Allowed roles | Anyone (anonymous) |
| Ownership / extra rules | `rememberMe: true` makes the cookie persistent (8-hour sliding expiry either way). Rate-limited per client IP. An antiforgery token from GET /api/auth/antiforgery is required even though the endpoint is anonymous. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Auth/AuthEndpoints.cs` |

**Purpose.** Checks the email and password and, on success, sets the HttpOnly `Medora.Auth` cookie and a fresh `XSRF-TOKEN` cookie bound to the new session. Returns the signed-in user and their role.

**Parameters:** none.

**Request body** (`application/json`, schema `LoginRequest` — see [Data models](#h-data-models))

```json
{
  "email": "nimal.perera@example.com",
  "password": "Example-Pass-123",
  "rememberMe": false
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Signed in. | `application/json` `MeResponse` |
| 400 | Validation failed (`errors` lists the messages per field). Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Invalid email or password. | `application/problem+json` `ProblemDetails` |
| 403 | Email not verified (`code`: `email_not_confirmed`) or account deactivated (`code`: `account_deactivated`). | `application/problem+json` `ProblemDetails` |
| 423 | Locked for 15 minutes after 5 failed attempts. | `application/problem+json` `ProblemDetails` |
| 429 | Too many requests from this client IP. Try again in a minute. | none |

**Successful response example** (200)

```json
{
  "id": "3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55",
  "email": "nimal.perera@example.com",
  "firstName": "Nimal",
  "lastName": "Perera",
  "role": "Patient"
}
```

**Error response example** (401, `application/problem+json`)

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Invalid email or password.",
  "status": 401,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="6-post-apiauthlogout"></a>6. Sign out

| Item | Value |
|---|---|
| Module | Authentication and Authorization |
| HTTP method | `POST` |
| Relative path | `/api/auth/logout` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/auth/logout` |
| Authentication | Not required |
| Allowed roles | Anyone (anonymous) |
| Ownership / extra rules | This endpoint has no request body; send an empty POST. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Auth/AuthEndpoints.cs` |

**Purpose.** Clears the authentication cookie and issues a new anonymous `XSRF-TOKEN`.

**Parameters:** none.

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 204 | Success. No response body. | none |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |

**Successful response:** `204 No Content` (empty body).


#### <a id="7-get-apiauthme"></a>7. Get the signed-in user

| Item | Value |
|---|---|
| Module | Authentication and Authorization |
| HTTP method | `GET` |
| Relative path | `/api/auth/me` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/auth/me` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Auth/AuthEndpoints.cs` |

**Purpose.** Returns the user of the current session. The Angular app uses it to restore the session after a page reload.

**Parameters:** none.

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `MeResponse` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": "3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55",
  "email": "nimal.perera@example.com",
  "firstName": "Nimal",
  "lastName": "Perera",
  "role": "Patient"
}
```


#### <a id="8-post-apiauthforgot-password"></a>8. Request a password reset email

| Item | Value |
|---|---|
| Module | Authentication and Authorization |
| HTTP method | `POST` |
| Relative path | `/api/auth/forgot-password` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/auth/forgot-password` |
| Authentication | Not required |
| Allowed roles | Anyone (anonymous) |
| Ownership / extra rules | Walk-in patients created by Admin use this to set their first password. Rate-limited per client IP. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Auth/AuthEndpoints.cs` |

**Purpose.** Sends a SIMULATED reset email (link valid for 1 hour by default) when the account exists, is verified and active. Always returns the same generic 202 response.

**Parameters:** none.

**Request body** (`application/json`, schema `EmailRequest` — see [Data models](#h-data-models))

```json
{
  "email": "nimal.perera@example.com"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 202 | Accepted (generic message). | `application/json` `MessageResponse` |
| 400 | Validation failed (`errors` lists the messages per field). Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 429 | Too many requests from this client IP. Try again in a minute. | none |

**Successful response example** (202)

```json
{
  "message": "If the details are valid, we have sent an email with the next steps."
}
```


#### <a id="9-post-apiauthreset-password"></a>9. Reset the password with a reset token

| Item | Value |
|---|---|
| Module | Authentication and Authorization |
| HTTP method | `POST` |
| Relative path | `/api/auth/reset-password` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/auth/reset-password` |
| Authentication | Not required |
| Allowed roles | Anyone (anonymous) |
| Ownership / extra rules | Rate-limited per client IP. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Auth/AuthEndpoints.cs` |

**Purpose.** Sets a new password using the token from the reset link. The token becomes unusable and all existing sessions of the user are signed out; any lockout is cleared.

**Parameters:** none.

**Request body** (`application/json`, schema `ResetPasswordRequest` — see [Data models](#h-data-models))

```json
{
  "email": "nimal.perera@example.com",
  "token": "Q2ZESjhGRXhhbXBsZVRva2Vu",
  "newPassword": "Example-Pass-456"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `MessageResponse` |
| 400 | Validation failed or the new password breaks the policy. Or: The link is invalid or has expired. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 429 | Too many requests from this client IP. Try again in a minute. | none |

**Successful response example** (200)

```json
{
  "message": "Your password has been reset. You can now sign in."
}
```


#### <a id="10-post-apiauthchange-password"></a>10. Change the signed-in user's password

| Item | Value |
|---|---|
| Module | Authentication and Authorization |
| HTTP method | `POST` |
| Relative path | `/api/auth/change-password` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/auth/change-password` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | None beyond the role check. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Auth/AuthEndpoints.cs` |

**Purpose.** Changes the password after checking the current one, then refreshes the session cookie.

**Parameters:** none.

**Request body** (`application/json`, schema `ChangePasswordRequest` — see [Data models](#h-data-models))

```json
{
  "currentPassword": "Example-Pass-123",
  "newPassword": "Example-Pass-456"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `MessageResponse` |
| 400 | Validation failed, the current password is wrong or the new password breaks the policy (`errors.password`). Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "message": "Your password has been changed."
}
```



### C.2 User Profile Management

The signed-in patient's or doctor's own profile.


#### <a id="11-get-apidoctorsme"></a>11. Get my doctor profile

| Item | Value |
|---|---|
| Module | User Profile Management |
| HTTP method | `GET` |
| Relative path | `/api/doctors/me` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/doctors/me` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Returns the signed-in doctor's profile (including `email` and `userId`).

**Parameters:** none.

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `DoctorSummaryDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Doctor). | `application/problem+json` `ProblemDetails` |
| 404 | Doctor profile not found. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 1,
  "name": "Dr. Kasun Fernando",
  "initials": "KF",
  "specializationId": 1,
  "specialization": "General Medicine",
  "title": "General Physician",
  "qualifications": "MBBS (Colombo)",
  "yearsExperience": 12,
  "consultationFee": 2500,
  "room": "Room 2",
  "bio": "General physician (fictional profile).",
  "isActive": true,
  "nextAvailable": "2026-12-11T09:00:00+05:30",
  "availableOnDate": true,
  "email": "kasun.fernando@medora.example",
  "invitationPending": false,
  "userId": "9a8b7c6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d"
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Doctor profile not found.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="12-get-apipatientsme"></a>12. Get my patient profile

| Item | Value |
|---|---|
| Module | User Profile Management |
| HTTP method | `GET` |
| Relative path | `/api/patients/me` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/patients/me` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Patient |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Returns the signed-in patient's profile, including their NIC.

**Parameters:** none.

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `PatientDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Patient). | `application/problem+json` `ProblemDetails` |
| 404 | Patient profile not found. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 7,
  "userId": "3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55",
  "firstName": "Nimal",
  "lastName": "Perera",
  "email": "nimal.perera@example.com",
  "phone": "0771234567",
  "dateOfBirth": "1990-04-12",
  "gender": "Male",
  "address": "12 Example Road, Colombo 05",
  "emergencyContact": "Sunil Perera 0779876543",
  "nic": "000000000000",
  "isActive": true,
  "emailConfirmed": true
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Patient profile not found.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="13-put-apipatientsme"></a>13. Update my patient profile

| Item | Value |
|---|---|
| Module | User Profile Management |
| HTTP method | `PUT` |
| Relative path | `/api/patients/me` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/patients/me` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Patient |
| Ownership / extra rules | NIC must be 9 digits + V/X or 12 digits. The NIC is stored encrypted (ASP.NET Core Data Protection). |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Updates the signed-in patient's name, phone, date of birth, gender, address, emergency contact and NIC. The email cannot be changed here (`email` is ignored).

**Parameters:** none.

**Request body** (`application/json`, schema `PatientUpsertRequest` — see [Data models](#h-data-models))

```json
{
  "firstName": "Nimal",
  "lastName": "Perera",
  "phone": "0771234567",
  "dateOfBirth": "1990-04-12",
  "gender": "Male",
  "address": "12 Example Road, Colombo 05",
  "emergencyContact": "Sunil Perera 0779876543",
  "nic": "000000000000"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `PatientDto` |
| 400 | Validation failed (`errors` lists the messages per field). Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Patient). | `application/problem+json` `ProblemDetails` |
| 404 | Patient profile not found. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 7,
  "userId": "3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55",
  "firstName": "Nimal",
  "lastName": "Perera",
  "email": "nimal.perera@example.com",
  "phone": "0771234567",
  "dateOfBirth": "1990-04-12",
  "gender": "Male",
  "address": "12 Example Road, Colombo 05",
  "emergencyContact": "Sunil Perera 0779876543",
  "nic": "000000000000",
  "isActive": true,
  "emailConfirmed": true
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Patient profile not found.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```



### C.3 User Account Management

Admin activates or deactivates patient and doctor accounts. Deactivation ends existing sessions immediately.


#### <a id="14-post-apiusersuseriddeactivate"></a>14. Deactivate a user account

| Item | Value |
|---|---|
| Module | User Account Management |
| HTTP method | `POST` |
| Relative path | `/api/users/{userId}/deactivate` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/users/3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55/deactivate` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Admin |
| Ownership / extra rules | This endpoint has no request body; send an empty POST. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Deactivates a patient or doctor account and rotates its security stamp, so existing sessions are rejected on their next request.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `userId` | path | `string (uuid)` | Yes | Identity user ID (GUID), e.g. `PatientDto.userId` or `DoctorSummaryDto.userId`. |

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `UserStatusResponse` |
| 400 | You cannot change your own account status. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Admin accounts are managed outside the application. Or: Signed in but not in an allowed role (Admin). | `application/problem+json` `ProblemDetails` |
| 404 | User not found. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "userId": "3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55",
  "isActive": false
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "User not found.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="15-post-apiusersuseridactivate"></a>15. Reactivate a user account

| Item | Value |
|---|---|
| Module | User Account Management |
| HTTP method | `POST` |
| Relative path | `/api/users/{userId}/activate` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/users/3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55/activate` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Admin |
| Ownership / extra rules | This endpoint has no request body; send an empty POST. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Reactivates a patient or doctor account.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `userId` | path | `string (uuid)` | Yes | Identity user ID (GUID). |

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `UserStatusResponse` |
| 400 | You cannot change your own account status. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Admin accounts are managed outside the application. Or: Signed in but not in an allowed role (Admin). | `application/problem+json` `ProblemDetails` |
| 404 | User not found. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "userId": "3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55",
  "isActive": true
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "User not found.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```



### C.4 Clinic Features and Public APIs

Public, read-only clinic feature switches used before sign-in.


#### <a id="16-get-apiclinicfeatures"></a>16. Get public clinic feature switches

| Item | Value |
|---|---|
| Module | Clinic Features and Public APIs |
| HTTP method | `GET` |
| Relative path | `/api/clinic/features` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/clinic/features` |
| Authentication | Not required |
| Allowed roles | Anyone (anonymous) |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Health/HealthEndpoints.cs` |

**Purpose.** Tells the landing and booking pages whether online consultation is enabled and how the join window is configured. The booking endpoint still enforces the switch on the server.

**Parameters:** none.

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `ClinicFeatures` |

**Successful response example** (200)

```json
{
  "onlineConsultation": true,
  "onlineJoinOpensMinutesBefore": 15,
  "onlineJoinClosesMinutesAfterEnd": 30
}
```



### C.5 Patient Management

Patient search and details for staff; walk-in patient registration and updates by Admin.


#### <a id="17-get-apipatients"></a>17. Search patients

| Item | Value |
|---|---|
| Module | Patient Management |
| HTTP method | `GET` |
| Relative path | `/api/patients` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/patients` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | Doctors only see patients who have (or had) an appointment with them. `nic` is returned to Admin only (`null` for doctors). |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Lists up to 200 patients, optionally filtered by name, email or phone.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `q` | query | `string` | No | Optional text matched against full name, email or phone. |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Matching patients. | `application/json` array of `PatientDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
[
  {
    "id": 7,
    "userId": "3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55",
    "firstName": "Nimal",
    "lastName": "Perera",
    "email": "nimal.perera@example.com",
    "phone": "0771234567",
    "dateOfBirth": "1990-04-12",
    "gender": "Male",
    "address": "12 Example Road, Colombo 05",
    "emergencyContact": "Sunil Perera 0779876543",
    "nic": "000000000000",
    "isActive": true,
    "emailConfirmed": true
  }
]
```


#### <a id="18-post-apipatients"></a>18. Register a walk-in patient

| Item | Value |
|---|---|
| Module | Patient Management |
| HTTP method | `POST` |
| Relative path | `/api/patients` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/patients` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Admin |
| Ownership / extra rules | None beyond the role check. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Admin creates a patient account without a password (email treated as verified because the desk checked it in person). The patient can later set a password with forgot-password.

**Parameters:** none.

**Request body** (`application/json`, schema `PatientUpsertRequest` — see [Data models](#h-data-models))

```json
{
  "firstName": "Sita",
  "lastName": "Fernando",
  "email": "sita.fernando@example.com",
  "phone": "0765554433",
  "dateOfBirth": "1985-09-02",
  "gender": "Female",
  "address": "4 Sample Lane, Kandy",
  "emergencyContact": "Ravi Fernando 0761112233",
  "nic": "000000000V"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 201 | Created. `Location: /api/patients/{id}`. | `application/json` `PatientDto` |
| 400 | Validation failed or `email` missing. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Admin). | `application/problem+json` `ProblemDetails` |
| 409 | An account with this email already exists. | `application/problem+json` `ProblemDetails` |

**Successful response example** (201)

```json
{
  "id": 31,
  "userId": "b4c3d2e1-f0a9-4b8c-9d7e-6f5a4b3c2d1e",
  "firstName": "Sita",
  "lastName": "Fernando",
  "email": "sita.fernando@example.com",
  "phone": "0765554433",
  "dateOfBirth": "1985-09-02",
  "gender": "Female",
  "address": "4 Sample Lane, Kandy",
  "emergencyContact": "Ravi Fernando 0761112233",
  "nic": "000000000V",
  "isActive": true,
  "emailConfirmed": true
}
```

**Error response example** (409, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "An account with this email already exists.",
  "status": 409,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="19-get-apipatientsid"></a>19. Get a patient

| Item | Value |
|---|---|
| Module | Patient Management |
| HTTP method | `GET` |
| Relative path | `/api/patients/{id}` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/patients/42` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | Doctors only for their own patients. `nic` is returned to Admin only. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Returns one patient's details.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Patient ID (integer, the patient profile ID, not the user ID). |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `PatientDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | A doctor requested a patient who is not their own. Or: Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Patient not found. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 7,
  "userId": "3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55",
  "firstName": "Nimal",
  "lastName": "Perera",
  "email": "nimal.perera@example.com",
  "phone": "0771234567",
  "dateOfBirth": "1990-04-12",
  "gender": "Male",
  "address": "12 Example Road, Colombo 05",
  "emergencyContact": "Sunil Perera 0779876543",
  "nic": "000000000000",
  "isActive": true,
  "emailConfirmed": true
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Patient not found.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="20-put-apipatientsid"></a>20. Update a patient

| Item | Value |
|---|---|
| Module | Patient Management |
| HTTP method | `PUT` |
| Relative path | `/api/patients/{id}` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/patients/42` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Admin |
| Ownership / extra rules | None beyond the role check. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Admin updates a patient's details (`email` is ignored).

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Patient ID (integer, the patient profile ID, not the user ID). |

**Request body** (`application/json`, schema `PatientUpsertRequest` — see [Data models](#h-data-models))

```json
{
  "firstName": "Sita",
  "lastName": "Fernando",
  "phone": "0765554433",
  "dateOfBirth": "1985-09-02",
  "gender": "Female",
  "address": "4 Sample Lane, Kandy",
  "emergencyContact": "Ravi Fernando 0761112233",
  "nic": "000000000V"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `PatientDto` |
| 400 | Validation failed (`errors` lists the messages per field). Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Patient not found. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 31,
  "userId": "3f2b8c1e-0d4a-4c7e-9a51-2b6f8e1d0c55",
  "firstName": "Sita",
  "lastName": "Fernando",
  "email": "sita.fernando@example.com",
  "phone": "0771234567",
  "dateOfBirth": "1990-04-12",
  "gender": "Male",
  "address": "12 Example Road, Colombo 05",
  "emergencyContact": "Sunil Perera 0779876543",
  "nic": "000000000000",
  "isActive": true,
  "emailConfirmed": true
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Patient not found.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```



### C.6 Doctor Management

Specializations, doctor search and doctor profiles.


#### <a id="21-get-apispecializations"></a>21. List specializations

| Item | Value |
|---|---|
| Module | Doctor Management |
| HTTP method | `GET` |
| Relative path | `/api/specializations` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/specializations` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Returns all medical specializations (used for the doctor search filter and doctor forms).

**Parameters:** none.

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | All specializations. | `application/json` array of `SpecializationDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
[
  {
    "id": 1,
    "name": "General Medicine",
    "practitionerTitle": "General Physician",
    "iconKey": "heart"
  },
  {
    "id": 2,
    "name": "Cardiology",
    "practitionerTitle": "Cardiologist",
    "iconKey": "pulse"
  }
]
```


#### <a id="22-get-apidoctors"></a>22. Search doctors

| Item | Value |
|---|---|
| Module | Doctor Management |
| HTTP method | `GET` |
| Relative path | `/api/doctors` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/doctors` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | `email`, `userId` and `invitationPending` are filled for Admin only. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Lists active doctors with their next available slot (searching 14 days ahead).

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `q` | query | `string` | No | Optional text matched against doctor name, specialization or practitioner title. |
| `specializationId` | query | `integer (int32)` | No | Optional specialization filter. |
| `date` | query | `string (date)` | No | Optional date (yyyy-MM-dd): only doctors with at least one free slot that day are returned. |
| `includeInactive` | query | `boolean` | No | Admin only: `true` also returns deactivated doctors. |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Matching doctors. | `application/json` array of `DoctorSummaryDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
[
  {
    "id": 1,
    "name": "Dr. Kasun Fernando",
    "initials": "KF",
    "specializationId": 1,
    "specialization": "General Medicine",
    "title": "General Physician",
    "qualifications": "MBBS (Colombo)",
    "yearsExperience": 12,
    "consultationFee": 2500,
    "room": "Room 2",
    "bio": "General physician (fictional profile).",
    "isActive": true,
    "nextAvailable": "2026-12-11T09:00:00+05:30",
    "availableOnDate": true,
    "email": null,
    "invitationPending": false,
    "userId": null
  }
]
```


#### <a id="23-get-apidoctorsid"></a>23. Get a doctor

| Item | Value |
|---|---|
| Module | Doctor Management |
| HTTP method | `GET` |
| Relative path | `/api/doctors/{id}` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/doctors/42` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Returns one doctor's profile and next available slot.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Doctor ID (integer, the doctor profile ID, not the user ID). |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `DoctorSummaryDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 404 | Doctor not found (or deactivated, for non-Admin callers). | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 1,
  "name": "Dr. Kasun Fernando",
  "initials": "KF",
  "specializationId": 1,
  "specialization": "General Medicine",
  "title": "General Physician",
  "qualifications": "MBBS (Colombo)",
  "yearsExperience": 12,
  "consultationFee": 2500,
  "room": "Room 2",
  "bio": "General physician (fictional profile).",
  "isActive": true,
  "nextAvailable": "2026-12-11T09:00:00+05:30",
  "availableOnDate": true,
  "email": null,
  "invitationPending": false,
  "userId": null
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Doctor not found (or deactivated, for non-Admin callers).",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="24-put-apidoctorsid"></a>24. Update a doctor profile

| Item | Value |
|---|---|
| Module | Doctor Management |
| HTTP method | `PUT` |
| Relative path | `/api/doctors/{id}` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/doctors/42` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | None beyond the role check. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Admin updates all profile fields. A doctor may update only their own name, phone, qualifications, years of experience and bio; fee, room and specialization changes by a doctor are ignored.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Doctor ID (integer, the doctor profile ID, not the user ID). |

**Request body** (`application/json`, schema `DoctorUpsertRequest` — see [Data models](#h-data-models))

```json
{
  "firstName": "Kamala",
  "lastName": "Silva",
  "phone": "0712345678",
  "specializationId": 1,
  "qualifications": "MBBS (Colombo), MD",
  "yearsExperience": 9,
  "consultationFee": 2750,
  "room": "Room 3",
  "bio": "General practitioner (fictional)."
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 204 | Updated. | none |
| 400 | Validation failed or unknown `specializationId`. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | A doctor tried to edit another doctor's profile. Or: Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Doctor not found. | `application/problem+json` `ProblemDetails` |

**Successful response:** `204 No Content` (empty body).

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Doctor not found.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```



### C.7 Doctor Invitation and Activation

Admin creates a doctor account without a password and sends a single-use invitation; the doctor activates it and sets their own password.


#### <a id="25-post-apiauthaccept-invitation"></a>25. Activate an invited doctor account

| Item | Value |
|---|---|
| Module | Doctor Invitation and Activation |
| HTTP method | `POST` |
| Relative path | `/api/auth/accept-invitation` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/auth/accept-invitation` |
| Authentication | Not required |
| Allowed roles | Anyone (anonymous) |
| Ownership / extra rules | Only for doctor accounts that have no password yet. Invitations expire (default 72 hours); a resend makes earlier links invalid. Rate-limited per client IP. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Auth/AuthEndpoints.cs` |

**Purpose.** Verifies the single-use invitation token, confirms the doctor's email and sets the doctor's own password in one save. The doctor can then sign in.

**Parameters:** none.

**Request body** (`application/json`, schema `AcceptInvitationRequest` — see [Data models](#h-data-models))

```json
{
  "userId": "7c1d2e3f-4a5b-4c6d-8e9f-0a1b2c3d4e5f",
  "token": "SW52aXRhdGlvbkV4YW1wbGU",
  "password": "Example-Pass-123"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `MessageResponse` |
| 400 | Validation failed or the password breaks the policy. Or: The invitation link is invalid, expired or already used. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 429 | Too many requests from this client IP. Try again in a minute. | none |

**Successful response example** (200)

```json
{
  "message": "Your account is active and your password has been set. You can now sign in."
}
```


#### <a id="26-post-apidoctorsinvitations"></a>26. Create a doctor account and send an invitation

| Item | Value |
|---|---|
| Module | Doctor Invitation and Activation |
| HTTP method | `POST` |
| Relative path | `/api/doctors/invitations` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/doctors/invitations` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Admin |
| Ownership / extra rules | The request has no password field: the Admin never sets a doctor's password. `email` is required here. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Creates the doctor's user account (Doctor role) and profile WITHOUT a password, then sends a SIMULATED invitation email with a single-use activation link.

**Parameters:** none.

**Request body** (`application/json`, schema `DoctorUpsertRequest` — see [Data models](#h-data-models))

```json
{
  "firstName": "Kamala",
  "lastName": "Silva",
  "email": "kamala.silva@example.com",
  "phone": "0712345678",
  "specializationId": 1,
  "qualifications": "MBBS (Colombo)",
  "yearsExperience": 8,
  "consultationFee": 2500,
  "room": "Room 3",
  "bio": "General practitioner (fictional)."
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 201 | Created. `Location: /api/doctors/{id}`. | `application/json` `DoctorInvitationCreatedResponse` |
| 400 | Validation failed, `email` missing or unknown `specializationId`. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Admin). | `application/problem+json` `ProblemDetails` |
| 409 | An account with this email already exists. | `application/problem+json` `ProblemDetails` |

**Successful response example** (201)

```json
{
  "id": 9,
  "message": "Doctor account created. An invitation has been sent to kamala.silva@example.com (simulated email). The doctor sets their own password when activating the account."
}
```

**Error response example** (409, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "An account with this email already exists.",
  "status": 409,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="27-post-apidoctorsidinvitationsresend"></a>27. Resend a doctor invitation

| Item | Value |
|---|---|
| Module | Doctor Invitation and Activation |
| HTTP method | `POST` |
| Relative path | `/api/doctors/{id}/invitations/resend` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/doctors/42/invitations/resend` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Admin |
| Ownership / extra rules | This endpoint has no request body; send an empty POST. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Rotates the doctor's security stamp (all earlier invitation links stop working) and sends a new SIMULATED invitation email.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Doctor ID (integer, the doctor profile ID, not the user ID). |

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `MessageResponse` |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Doctor not found. | `application/problem+json` `ProblemDetails` |
| 409 | The doctor has already set a password. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "message": "Invitation sent again (simulated email). Earlier invitation links no longer work."
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Doctor not found.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```



### C.8 Doctor Schedule and Availability

Weekly doctor sessions and the bookable time slots computed from them.


#### <a id="28-get-apidoctorsidslots"></a>28. Get a doctor's time slots for a day

| Item | Value |
|---|---|
| Module | Doctor Schedule and Availability |
| HTTP method | `GET` |
| Relative path | `/api/doctors/{id}/slots` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/doctors/42/slots?date=2026-12-15` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Computes the day's slots from the doctor's weekly sessions. A slot is `available: false` when it is in the past, during leave or overlaps an existing appointment.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Doctor ID (integer). |
| `date` | query | `string (date)` | Yes | Required day (yyyy-MM-dd, clinic time). |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Slots in clinic time (+05:30). | `application/json` array of `Slot` |
| 400 | `date` missing or not a valid yyyy-MM-dd date. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 404 | Doctor not found or inactive. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
[
  {
    "startAt": "2026-12-15T09:00:00+05:30",
    "endAt": "2026-12-15T09:30:00+05:30",
    "available": false
  },
  {
    "startAt": "2026-12-15T09:30:00+05:30",
    "endAt": "2026-12-15T10:00:00+05:30",
    "available": true
  }
]
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Doctor not found or inactive.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="29-get-apidoctorsidsessions"></a>29. Get a doctor's weekly sessions

| Item | Value |
|---|---|
| Module | Doctor Schedule and Availability |
| HTTP method | `GET` |
| Relative path | `/api/doctors/{id}/sessions` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/doctors/42/sessions` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Returns the current and future weekly sessions. `dayOfWeek`: 0 = Sunday … 6 = Saturday; times are HH:mm.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Doctor ID (integer, the doctor profile ID, not the user ID). |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Sessions (an empty list if none, including for an unknown doctor ID). | `application/json` array of `SessionDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
[
  {
    "id": 11,
    "dayOfWeek": 1,
    "startTime": "09:00",
    "endTime": "12:00",
    "slotMinutes": 30
  },
  {
    "id": 12,
    "dayOfWeek": 3,
    "startTime": "14:00",
    "endTime": "17:00",
    "slotMinutes": 15
  }
]
```


#### <a id="30-put-apidoctorsidsessions"></a>30. Replace a doctor's weekly sessions

| Item | Value |
|---|---|
| Module | Doctor Schedule and Availability |
| HTTP method | `PUT` |
| Relative path | `/api/doctors/{id}/sessions` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/doctors/42/sessions` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | A doctor may manage only their own schedule; Admin may manage any doctor's schedule. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Replaces the weekly schedule from today. Past sessions are kept for history. Returns the new sessions.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Doctor ID (integer, the doctor profile ID, not the user ID). |

**Request body** (`application/json`, schema `array of SessionInput` — see [Data models](#h-data-models))

```json
[
  {
    "dayOfWeek": 1,
    "startTime": "09:00",
    "endTime": "12:00",
    "slotMinutes": 30
  },
  {
    "dayOfWeek": 3,
    "startTime": "14:00",
    "endTime": "17:00",
    "slotMinutes": 15
  }
]
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | The new sessions. | `application/json` array of `SessionDto` |
| 400 | Invalid times, slot length not 15/30/45/60, times not on the quarter hour, or overlapping sessions on the same day. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | A doctor tried to change another doctor's schedule. Or: Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |
| 409 | Doctor sessions must not overlap (database trigger). | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
[
  {
    "id": 11,
    "dayOfWeek": 1,
    "startTime": "09:00",
    "endTime": "12:00",
    "slotMinutes": 30
  },
  {
    "id": 12,
    "dayOfWeek": 3,
    "startTime": "14:00",
    "endTime": "17:00",
    "slotMinutes": 15
  }
]
```

**Error response example** (409, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Doctor sessions must not overlap (database trigger).",
  "status": 409,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```



### C.9 Doctor Leave Management

Doctor leave periods (they block slots; overlaps are rejected).


#### <a id="31-get-apidoctorsidleaves"></a>31. Get a doctor's leave periods

| Item | Value |
|---|---|
| Module | Doctor Leave Management |
| HTTP method | `GET` |
| Relative path | `/api/doctors/{id}/leaves` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/doctors/42/leaves` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | Own leave for doctors; any doctor for Admin. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Returns leave periods that ended in the last 30 days or later.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Doctor ID (integer, the doctor profile ID, not the user ID). |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Leave periods. | `application/json` array of `LeaveDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | A doctor requested another doctor's leave. Or: Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
[
  {
    "id": 3,
    "startAt": "2026-12-24T00:00:00+05:30",
    "endAt": "2026-12-26T23:59:00+05:30",
    "reason": "Annual leave"
  }
]
```


#### <a id="32-post-apidoctorsidleaves"></a>32. Add a leave period

| Item | Value |
|---|---|
| Module | Doctor Leave Management |
| HTTP method | `POST` |
| Relative path | `/api/doctors/{id}/leaves` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/doctors/42/leaves` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | Rejected while confirmed appointments exist in the period (reschedule or cancel them first). |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Adds a leave period and returns the updated list (status 200, not 201).

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Doctor ID (integer, the doctor profile ID, not the user ID). |

**Request body** (`application/json`, schema `LeaveRequest` — see [Data models](#h-data-models))

```json
{
  "startAt": "2026-12-24T00:00:00+05:30",
  "endAt": "2026-12-26T23:59:00+05:30",
  "reason": "Annual leave"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Updated leave list. | `application/json` array of `LeaveDto` |
| 400 | `endAt` is not after `startAt`. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | A doctor tried to add leave for another doctor. Or: Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |
| 409 | Confirmed appointments fall in this period, or it overlaps an existing leave. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
[
  {
    "id": 3,
    "startAt": "2026-12-24T00:00:00+05:30",
    "endAt": "2026-12-26T23:59:00+05:30",
    "reason": "Annual leave"
  }
]
```

**Error response example** (409, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Confirmed appointments fall in this period, or it overlaps an existing leave.",
  "status": 409,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="33-delete-apidoctorsidleavesleaveid"></a>33. Delete a leave period

| Item | Value |
|---|---|
| Module | Doctor Leave Management |
| HTTP method | `DELETE` |
| Relative path | `/api/doctors/{id}/leaves/{leaveId}` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/doctors/42/leaves/3` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | None beyond the role check. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Directory/DirectoryEndpoints.cs` |

**Purpose.** Removes one leave period of the doctor.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Doctor ID (integer). |
| `leaveId` | path | `integer (int32)` | Yes | Leave ID (integer). |

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 204 | Deleted. | none |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | A doctor tried to delete another doctor's leave. Or: Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Leave not found. | `application/problem+json` `ProblemDetails` |

**Successful response:** `204 No Content` (empty body).

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Leave not found.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```



### C.10 Appointment Management

In-person and online booking, listing, cancellation, rescheduling, no-show, completion and reminders. Double booking is prevented by serializable transactions and unique time-block indexes.


#### <a id="34-get-apiappointments"></a>34. List appointments

| Item | Value |
|---|---|
| Module | Appointment Management |
| HTTP method | `GET` |
| Relative path | `/api/appointments` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments?scope=upcoming` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | Ownership: patients see only their own appointments, doctors only their own, Admin all. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Lists appointments visible to the caller (up to `take`, default 200, maximum 500). Upcoming and default lists are sorted by start time ascending; `scope=past` descending.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `scope` | query | `string` | No | `upcoming` (Confirmed or CheckedIn, not yet ended) or `past` (ended, Completed, Cancelled or NoShow). Omit for all. |
| `date` | query | `string (date)` | No | Only appointments starting on this day (yyyy-MM-dd, clinic time). |
| `from` | query | `string (date)` | No | Only appointments starting on or after this day. |
| `to` | query | `string (date)` | No | Only appointments starting on or before this day. |
| `doctorId` | query | `integer (int32)` | No | Filter by doctor ID. |
| `patientId` | query | `integer (int32)` | No | Filter by patient ID. |
| `status` | query | `string` | No | Filter by status: Confirmed, CheckedIn, Completed, Cancelled or NoShow (case-insensitive; unknown values are ignored). |
| `q` | query | `string` | No | Text matched against reference, patient name or doctor name. |
| `take` | query | `integer (int32)` | No | Maximum rows (1–500, default 200). |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Appointments. | `application/json` array of `AppointmentDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
[
  {
    "id": 42,
    "reference": "MED-482915",
    "status": "Confirmed",
    "startAt": "2026-12-15T09:30:00+05:30",
    "endAt": "2026-12-15T10:00:00+05:30",
    "reason": "Follow-up visit",
    "channel": "Online",
    "doctor": {
      "id": 1,
      "name": "Dr. Kasun Fernando",
      "specialization": "General Medicine",
      "title": "General Physician",
      "fee": 2500
    },
    "patient": {
      "id": 7,
      "name": "Nimal Perera",
      "email": "nimal.perera@example.com",
      "phone": "0771234567"
    },
    "paymentStatus": "Pending",
    "amountPaid": null,
    "paymentMethod": null,
    "checkedInAt": null,
    "cancelReason": null,
    "hasMedicalRecord": false,
    "canPatientChange": true,
    "consultationType": "Online",
    "hasMeetingLink": false,
    "joinOpensAt": "2026-12-15T09:15:00+05:30",
    "joinClosesAt": "2026-12-15T10:30:00+05:30"
  },
  {
    "id": 43,
    "reference": "MED-559102",
    "status": "Confirmed",
    "startAt": "2026-12-15T09:30:00+05:30",
    "endAt": "2026-12-15T10:00:00+05:30",
    "reason": "Follow-up visit",
    "channel": "Online",
    "doctor": {
      "id": 1,
      "name": "Dr. Kasun Fernando",
      "specialization": "General Medicine",
      "title": "General Physician",
      "fee": 2500
    },
    "patient": {
      "id": 7,
      "name": "Nimal Perera",
      "email": "nimal.perera@example.com",
      "phone": "0771234567"
    },
    "paymentStatus": "Pending",
    "amountPaid": null,
    "paymentMethod": null,
    "checkedInAt": null,
    "cancelReason": null,
    "hasMedicalRecord": false,
    "canPatientChange": true,
    "consultationType": "InPerson",
    "hasMeetingLink": false,
    "joinOpensAt": null,
    "joinClosesAt": null
  }
]
```


#### <a id="35-post-apiappointments"></a>35. Book an appointment

| Item | Value |
|---|---|
| Module | Appointment Management |
| HTTP method | `POST` |
| Relative path | `/api/appointments` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Patient, Admin |
| Ownership / extra rules | `startAt` must exactly match a free slot from GET /api/doctors/{id}/slots. Double booking (overlapping intervals for the doctor or the patient) is blocked by a serializable transaction and unique time-block indexes. `consultationType`: `InPerson` (default) or `Online`. `patientId` is ignored for patients. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Books an in-person or online appointment. The appointment is created directly as `Confirmed`; payment is separate and optional before the visit. A Patient books for themself; an Admin books for a patient (`patientId`, booking channel `Reception`, used for walk-ins).

**Parameters:** none.

**Request body** (`application/json`, schema `BookRequest` — see [Data models](#h-data-models))

```json
{
  "doctorId": 1,
  "startAt": "2026-12-15T09:30:00+05:30",
  "reason": "Follow-up visit",
  "consultationType": "Online"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 201 | Created and confirmed. `Location: /api/appointments/{id}`. | `application/json` `AppointmentDto` |
| 400 | Validation failed, unknown/inactive doctor (`errors.doctorId`) or Admin without `patientId`. Or: The patient account is deactivated. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | The signed-in patient has no patient profile. Or: Signed in but not in an allowed role (Patient, Admin). | `application/problem+json` `ProblemDetails` |
| 409 | Slot in the past, outside the doctor's sessions, already taken, the patient already has an appointment at that time, or online consultation disabled (`code`: `online_unavailable`). | `application/problem+json` `ProblemDetails` |

**Successful response example** (201)

```json
{
  "id": 42,
  "reference": "MED-482915",
  "status": "Confirmed",
  "startAt": "2026-12-15T09:30:00+05:30",
  "endAt": "2026-12-15T10:00:00+05:30",
  "reason": "Follow-up visit",
  "channel": "Online",
  "doctor": {
    "id": 1,
    "name": "Dr. Kasun Fernando",
    "specialization": "General Medicine",
    "title": "General Physician",
    "fee": 2500
  },
  "patient": {
    "id": 7,
    "name": "Nimal Perera",
    "email": "nimal.perera@example.com",
    "phone": "0771234567"
  },
  "paymentStatus": "Pending",
  "amountPaid": null,
  "paymentMethod": null,
  "checkedInAt": null,
  "cancelReason": null,
  "hasMedicalRecord": false,
  "canPatientChange": true,
  "consultationType": "Online",
  "hasMeetingLink": false,
  "joinOpensAt": "2026-12-15T09:15:00+05:30",
  "joinClosesAt": "2026-12-15T10:30:00+05:30"
}
```

**Error response example** (409, `application/problem+json`)

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "This time slot is no longer available. Please choose another time.",
  "status": 409,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="36-get-apiappointmentsid"></a>36. Get an appointment

| Item | Value |
|---|---|
| Module | Appointment Management |
| HTTP method | `GET` |
| Relative path | `/api/appointments/{id}` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | Patients: own; doctors: own; Admin: all. Other users' appointments return 404. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Returns one appointment. The meeting link is never included (only `hasMeetingLink`).

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `AppointmentDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 404 | Not found or not visible to the caller. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 42,
  "reference": "MED-482915",
  "status": "Confirmed",
  "startAt": "2026-12-15T09:30:00+05:30",
  "endAt": "2026-12-15T10:00:00+05:30",
  "reason": "Follow-up visit",
  "channel": "Online",
  "doctor": {
    "id": 1,
    "name": "Dr. Kasun Fernando",
    "specialization": "General Medicine",
    "title": "General Physician",
    "fee": 2500
  },
  "patient": {
    "id": 7,
    "name": "Nimal Perera",
    "email": "nimal.perera@example.com",
    "phone": "0771234567"
  },
  "paymentStatus": "Pending",
  "amountPaid": null,
  "paymentMethod": null,
  "checkedInAt": null,
  "cancelReason": null,
  "hasMedicalRecord": false,
  "canPatientChange": true,
  "consultationType": "Online",
  "hasMeetingLink": false,
  "joinOpensAt": "2026-12-15T09:15:00+05:30",
  "joinClosesAt": "2026-12-15T10:30:00+05:30"
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found or not visible to the caller.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="37-post-apiappointmentsidcancel"></a>37. Cancel an appointment

| Item | Value |
|---|---|
| Module | Appointment Management |
| HTTP method | `POST` |
| Relative path | `/api/appointments/{id}/cancel` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/cancel` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Patient, Admin |
| Ownership / extra rules | Patients: own appointments, only up to the cut-off. Admin: any confirmed appointment at any time. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Cancels a confirmed appointment, frees the slot, deletes any meeting link and marks any successful (simulated) payment as Refunded.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Request body** (`application/json`, schema `CancelRequest` — see [Data models](#h-data-models))

```json
{
  "reason": "Unable to attend"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Cancelled. | `application/json` `AppointmentDto` |
| 400 | Validation failed (`errors` lists the messages per field). Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Patient, Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Not found or not visible to the caller. | `application/problem+json` `ProblemDetails` |
| 409 | Not Confirmed, or a patient is past the change cut-off (default 2 hours before the start). | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 42,
  "reference": "MED-482915",
  "status": "Cancelled",
  "startAt": "2026-12-15T09:30:00+05:30",
  "endAt": "2026-12-15T10:00:00+05:30",
  "reason": "Follow-up visit",
  "channel": "Online",
  "doctor": {
    "id": 1,
    "name": "Dr. Kasun Fernando",
    "specialization": "General Medicine",
    "title": "General Physician",
    "fee": 2500
  },
  "patient": {
    "id": 7,
    "name": "Nimal Perera",
    "email": "nimal.perera@example.com",
    "phone": "0771234567"
  },
  "paymentStatus": "Not required",
  "amountPaid": null,
  "paymentMethod": null,
  "checkedInAt": null,
  "cancelReason": "Unable to attend",
  "hasMedicalRecord": false,
  "canPatientChange": false,
  "consultationType": "Online",
  "hasMeetingLink": false,
  "joinOpensAt": "2026-12-15T09:15:00+05:30",
  "joinClosesAt": "2026-12-15T10:30:00+05:30"
}
```

**Error response example** (409, `application/problem+json`)

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Appointments can only be cancelled online up to 2 hours before the start time. Please contact the clinic.",
  "status": 409,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="38-post-apiappointmentsidreschedule"></a>38. Reschedule an appointment

| Item | Value |
|---|---|
| Module | Appointment Management |
| HTTP method | `POST` |
| Relative path | `/api/appointments/{id}/reschedule` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/reschedule` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Patient, Admin |
| Ownership / extra rules | Patients: own appointments, only up to the cut-off. Admin: any confirmed appointment. Same double-booking protection as booking. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Moves a confirmed appointment to another free slot of the same doctor. An online consultation keeps its meeting link (the doctor is reminded to update the Zoom meeting).

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Request body** (`application/json`, schema `RescheduleRequest` — see [Data models](#h-data-models))

```json
{
  "startAt": "2026-12-16T10:00:00+05:30"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Rescheduled. | `application/json` `AppointmentDto` |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Patient, Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Not found or not visible to the caller. | `application/problem+json` `ProblemDetails` |
| 409 | Not Confirmed, past the patient cut-off, or the new slot is not available. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 42,
  "reference": "MED-482915",
  "status": "Confirmed",
  "startAt": "2026-12-16T10:00:00+05:30",
  "endAt": "2026-12-16T10:30:00+05:30",
  "reason": "Follow-up visit",
  "channel": "Online",
  "doctor": {
    "id": 1,
    "name": "Dr. Kasun Fernando",
    "specialization": "General Medicine",
    "title": "General Physician",
    "fee": 2500
  },
  "patient": {
    "id": 7,
    "name": "Nimal Perera",
    "email": "nimal.perera@example.com",
    "phone": "0771234567"
  },
  "paymentStatus": "Pending",
  "amountPaid": null,
  "paymentMethod": null,
  "checkedInAt": null,
  "cancelReason": null,
  "hasMedicalRecord": false,
  "canPatientChange": true,
  "consultationType": "Online",
  "hasMeetingLink": false,
  "joinOpensAt": "2026-12-16T09:45:00+05:30",
  "joinClosesAt": "2026-12-16T11:00:00+05:30"
}
```

**Error response example** (409, `application/problem+json`)

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "This time slot is no longer available. Please choose another time.",
  "status": 409,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="39-post-apiappointmentsidno-show"></a>39. Mark an appointment as no-show

| Item | Value |
|---|---|
| Module | Appointment Management |
| HTTP method | `POST` |
| Relative path | `/api/appointments/{id}/no-show` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/no-show` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | Doctors: own appointments only. Admin: all. This endpoint has no request body; send an empty POST. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Marks a confirmed appointment whose start time has passed as `NoShow` and deletes any meeting link.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `AppointmentDto` |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Not found or not visible to the caller. | `application/problem+json` `ProblemDetails` |
| 409 | Not Confirmed, or the appointment has not started yet. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 43,
  "reference": "MED-559102",
  "status": "NoShow",
  "startAt": "2026-12-15T09:30:00+05:30",
  "endAt": "2026-12-15T10:00:00+05:30",
  "reason": "Follow-up visit",
  "channel": "Online",
  "doctor": {
    "id": 1,
    "name": "Dr. Kasun Fernando",
    "specialization": "General Medicine",
    "title": "General Physician",
    "fee": 2500
  },
  "patient": {
    "id": 7,
    "name": "Nimal Perera",
    "email": "nimal.perera@example.com",
    "phone": "0771234567"
  },
  "paymentStatus": "Pending",
  "amountPaid": null,
  "paymentMethod": null,
  "checkedInAt": null,
  "cancelReason": null,
  "hasMedicalRecord": false,
  "canPatientChange": false,
  "consultationType": "InPerson",
  "hasMeetingLink": false,
  "joinOpensAt": null,
  "joinClosesAt": null
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found or not visible to the caller.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="40-post-apiappointmentsidcomplete"></a>40. Complete a consultation

| Item | Value |
|---|---|
| Module | Appointment Management |
| HTTP method | `POST` |
| Relative path | `/api/appointments/{id}/complete` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/complete` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor |
| Ownership / extra rules | Only the appointment's own doctor. This endpoint has no request body; send an empty POST. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Marks a Confirmed or CheckedIn appointment as `Completed` and deletes any meeting link. Consultation notes must be saved first.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `AppointmentDto` |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Doctor). | `application/problem+json` `ProblemDetails` |
| 404 | Not found or not the doctor's own appointment. | `application/problem+json` `ProblemDetails` |
| 409 | Wrong status, or no consultation notes saved yet. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 43,
  "reference": "MED-559102",
  "status": "Completed",
  "startAt": "2026-12-15T09:30:00+05:30",
  "endAt": "2026-12-15T10:00:00+05:30",
  "reason": "Follow-up visit",
  "channel": "Online",
  "doctor": {
    "id": 1,
    "name": "Dr. Kasun Fernando",
    "specialization": "General Medicine",
    "title": "General Physician",
    "fee": 2500
  },
  "patient": {
    "id": 7,
    "name": "Nimal Perera",
    "email": "nimal.perera@example.com",
    "phone": "0771234567"
  },
  "paymentStatus": "Pending",
  "amountPaid": null,
  "paymentMethod": null,
  "checkedInAt": null,
  "cancelReason": null,
  "hasMedicalRecord": true,
  "canPatientChange": false,
  "consultationType": "InPerson",
  "hasMeetingLink": false,
  "joinOpensAt": null,
  "joinClosesAt": null
}
```

**Error response example** (409, `application/problem+json`)

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Please save the consultation notes before completing the appointment.",
  "status": 409,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="41-post-apiappointmentsidreminders"></a>41. Send a reminder now

| Item | Value |
|---|---|
| Module | Appointment Management |
| HTTP method | `POST` |
| Relative path | `/api/appointments/{id}/reminders` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/reminders` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Admin |
| Ownership / extra rules | Automatic reminders are also sent by a background service 24 h and 2 h before. This endpoint has no request body; send an empty POST. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Sends a reminder for a confirmed appointment: in-app notification, SIMULATED email and (if the patient has a phone number) SIMULATED SMS. Online reminders explain how to join but never contain the link.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `MessageResponse` |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Appointment not found. | `application/problem+json` `ProblemDetails` |
| 409 | Not Confirmed. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "message": "Reminder sent (simulated email/SMS and in-app notification)."
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Appointment not found.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```



### C.11 Patient Check-in

Admin checks in a patient who has arrived for an in-person appointment (online consultations need no check-in).


#### <a id="42-post-apiappointmentsidcheck-in"></a>42. Check in a patient

| Item | Value |
|---|---|
| Module | Patient Check-in |
| HTTP method | `POST` |
| Relative path | `/api/appointments/{id}/check-in` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/check-in` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Admin |
| Ownership / extra rules | This endpoint has no request body; send an empty POST. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Marks an in-person, confirmed appointment as `CheckedIn` on the appointment day and notifies the doctor.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `AppointmentDto` |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Appointment not found. | `application/problem+json` `ProblemDetails` |
| 409 | Not Confirmed, an online consultation (no check-in needed), or not the appointment day. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 43,
  "reference": "MED-559102",
  "status": "CheckedIn",
  "startAt": "2026-12-15T09:30:00+05:30",
  "endAt": "2026-12-15T10:00:00+05:30",
  "reason": "Follow-up visit",
  "channel": "Online",
  "doctor": {
    "id": 1,
    "name": "Dr. Kasun Fernando",
    "specialization": "General Medicine",
    "title": "General Physician",
    "fee": 2500
  },
  "patient": {
    "id": 7,
    "name": "Nimal Perera",
    "email": "nimal.perera@example.com",
    "phone": "0771234567"
  },
  "paymentStatus": "Pending",
  "amountPaid": null,
  "paymentMethod": null,
  "checkedInAt": "2026-12-15T09:22:40.0000000+05:30",
  "cancelReason": null,
  "hasMedicalRecord": false,
  "canPatientChange": false,
  "consultationType": "InPerson",
  "hasMeetingLink": false,
  "joinOpensAt": null,
  "joinClosesAt": null
}
```

**Error response example** (409, `application/problem+json`)

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Online consultations do not need check-in.",
  "status": 409,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```



### C.12 Payment Management

SIMULATED payments only (no real gateway, no card data). Payment is separate from confirmation: a booked appointment is already Confirmed.


#### <a id="43-post-apiappointmentsidpaymentssimulated"></a>43. Make a SIMULATED card payment

| Item | Value |
|---|---|
| Module | Payment Management |
| HTTP method | `POST` |
| Relative path | `/api/appointments/{id}/payments/simulated` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/payments/simulated` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Patient |
| Ownership / extra rules | Payment does not change the appointment status: appointments are confirmed at booking. Only one successful payment per appointment (unique index). Payments are refunded (simulated) when the appointment is cancelled. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Records a SIMULATED card payment for the patient's own appointment (no card data is collected; `outcome` chooses the result). The amount is the doctor's consultation fee in LKR.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Request body** (`application/json`, schema `SimulatedPaymentRequest` — see [Data models](#h-data-models))

```json
{
  "outcome": "success"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Payment succeeded (`paymentStatus`: `Paid`). | `application/json` `AppointmentDto` |
| 400 | `outcome` must be `success` or `fail`. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 402 | Simulated payment declined; no money taken (`transactionReference` in the body). | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Patient). | `application/problem+json` `ProblemDetails` |
| 404 | Not found or not the patient's own appointment. | `application/problem+json` `ProblemDetails` |
| 409 | Already paid, or the appointment is Cancelled or NoShow. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 42,
  "reference": "MED-482915",
  "status": "Confirmed",
  "startAt": "2026-12-15T09:30:00+05:30",
  "endAt": "2026-12-15T10:00:00+05:30",
  "reason": "Follow-up visit",
  "channel": "Online",
  "doctor": {
    "id": 1,
    "name": "Dr. Kasun Fernando",
    "specialization": "General Medicine",
    "title": "General Physician",
    "fee": 2500
  },
  "patient": {
    "id": 7,
    "name": "Nimal Perera",
    "email": "nimal.perera@example.com",
    "phone": "0771234567"
  },
  "paymentStatus": "Paid",
  "amountPaid": 2500,
  "paymentMethod": "SimulatedCard",
  "checkedInAt": null,
  "cancelReason": null,
  "hasMedicalRecord": false,
  "canPatientChange": true,
  "consultationType": "Online",
  "hasMeetingLink": false,
  "joinOpensAt": "2026-12-15T09:15:00+05:30",
  "joinClosesAt": "2026-12-15T10:30:00+05:30"
}
```

**Error response example** (402, `application/problem+json`)

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.3",
  "title": "The simulated payment was declined. No money was taken.",
  "status": 402,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00",
  "transactionReference": "SIM-1A2B3C4D5E6F7A8B"
}
```


#### <a id="44-post-apiappointmentsidpaymentscash"></a>44. Record a cash payment

| Item | Value |
|---|---|
| Module | Payment Management |
| HTTP method | `POST` |
| Relative path | `/api/appointments/{id}/payments/cash` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/payments/cash` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Admin |
| Ownership / extra rules | This endpoint has no request body; send an empty POST. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Admin records a cash payment at reception for the consultation fee.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Recorded (`paymentStatus`: `Paid`). | `application/json` `AppointmentDto` |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Appointment not found. | `application/problem+json` `ProblemDetails` |
| 409 | Already paid, or the appointment is Cancelled or NoShow. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 43,
  "reference": "MED-559102",
  "status": "Confirmed",
  "startAt": "2026-12-15T09:30:00+05:30",
  "endAt": "2026-12-15T10:00:00+05:30",
  "reason": "Follow-up visit",
  "channel": "Online",
  "doctor": {
    "id": 1,
    "name": "Dr. Kasun Fernando",
    "specialization": "General Medicine",
    "title": "General Physician",
    "fee": 2500
  },
  "patient": {
    "id": 7,
    "name": "Nimal Perera",
    "email": "nimal.perera@example.com",
    "phone": "0771234567"
  },
  "paymentStatus": "Paid",
  "amountPaid": 2500,
  "paymentMethod": "Cash",
  "checkedInAt": null,
  "cancelReason": null,
  "hasMedicalRecord": false,
  "canPatientChange": true,
  "consultationType": "InPerson",
  "hasMeetingLink": false,
  "joinOpensAt": null,
  "joinClosesAt": null
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Appointment not found.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```



### C.13 Medical Records Management

Consultation notes. Patients see the clinical summary only; private notes go only to the doctor who wrote them; Admin has no access.


#### <a id="45-get-apipatientspatientidhistory"></a>45. Get a patient's medical history

| Item | Value |
|---|---|
| Module | Medical Records Management |
| HTTP method | `GET` |
| Relative path | `/api/patients/{patientId}/history` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/patients/7/history` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor |
| Ownership / extra rules | Doctors only, for their own patients (decision D21). |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Returns every consultation record of the patient, newest first. Private `notes` are returned only for visits recorded by the calling doctor (`null` for other doctors' visits). The access is audited.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `patientId` | path | `integer (int32)` | Yes | Patient ID (integer). |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Records. | `application/json` array of `MedicalRecordDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | The patient has never had an appointment with this doctor. Or: Signed in but not in an allowed role (Doctor). | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
[
  {
    "id": 5,
    "appointmentId": 42,
    "complaint": "Mild headache for three days",
    "diagnosis": "Tension-type headache",
    "treatment": "Rest and hydration",
    "prescription": "Paracetamol 500 mg as needed",
    "notes": "Private note for the treating doctor only (fictional).",
    "followUpDate": "2026-12-22",
    "updatedAtUtc": "2026-12-15T04:20:11.5133333",
    "doctorName": "Dr. Kasun Fernando",
    "appointmentAt": "2026-12-15T09:30:00+05:30"
  },
  {
    "id": 2,
    "appointmentId": 17,
    "complaint": "Mild headache for three days",
    "diagnosis": "Tension-type headache",
    "treatment": "Rest and hydration",
    "prescription": "Paracetamol 500 mg as needed",
    "notes": null,
    "followUpDate": null,
    "updatedAtUtc": "2026-12-15T04:20:11.5133333",
    "doctorName": "Dr. Shalini Perera",
    "appointmentAt": "2026-11-20T15:00:00+05:30"
  }
]
```

**Error response example** (403, `application/problem+json`)

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "You can only view records of your own patients.",
  "status": 403,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="46-get-apiappointmentsidmedical-record"></a>46. Get the consultation notes of an appointment

| Item | Value |
|---|---|
| Module | Medical Records Management |
| HTTP method | `GET` |
| Relative path | `/api/appointments/{id}/medical-record` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/medical-record` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Patient, Doctor |
| Ownership / extra rules | Only the appointment's patient or doctor. Admin has no access (403). Private notes are never sent to patients. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Returns the consultation record. Patients receive the clinical summary with `notes: null`; the appointment's doctor receives everything. Each read is audited.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `MedicalRecordDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Patient, Doctor). | `application/problem+json` `ProblemDetails` |
| 404 | Appointment not visible to the caller, or no notes recorded yet. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 5,
  "appointmentId": 42,
  "complaint": "Mild headache for three days",
  "diagnosis": "Tension-type headache",
  "treatment": "Rest and hydration",
  "prescription": "Paracetamol 500 mg as needed",
  "notes": null,
  "followUpDate": "2026-12-22",
  "updatedAtUtc": "2026-12-15T04:20:11.5133333",
  "doctorName": "Dr. Kasun Fernando",
  "appointmentAt": "2026-12-15T09:30:00+05:30"
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Appointment not visible to the caller, or no notes recorded yet.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="47-put-apiappointmentsidmedical-record"></a>47. Save the consultation notes

| Item | Value |
|---|---|
| Module | Medical Records Management |
| HTTP method | `PUT` |
| Relative path | `/api/appointments/{id}/medical-record` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/medical-record` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor |
| Ownership / extra rules | Only the appointment's own doctor. Complaint, diagnosis, treatment, prescription and notes are encrypted at rest (ASP.NET Core Data Protection). |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/AppointmentEndpoints.cs` |

**Purpose.** Creates or replaces the consultation record of the doctor's own appointment. Each write is audited.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Request body** (`application/json`, schema `MedicalRecordRequest` — see [Data models](#h-data-models))

```json
{
  "complaint": "Mild headache for three days",
  "diagnosis": "Tension-type headache",
  "treatment": "Rest and hydration",
  "prescription": "Paracetamol 500 mg as needed",
  "notes": "Private note for the treating doctor only (fictional).",
  "followUpDate": "2026-12-22"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `MedicalRecordDto` |
| 400 | Validation failed (`errors` lists the messages per field). Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Doctor). | `application/problem+json` `ProblemDetails` |
| 404 | Not found or not the doctor's own appointment. | `application/problem+json` `ProblemDetails` |
| 409 | The appointment is Cancelled/NoShow, or it is not yet the appointment day. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "id": 5,
  "appointmentId": 42,
  "complaint": "Mild headache for three days",
  "diagnosis": "Tension-type headache",
  "treatment": "Rest and hydration",
  "prescription": "Paracetamol 500 mg as needed",
  "notes": "Private note for the treating doctor only (fictional).",
  "followUpDate": "2026-12-22",
  "updatedAtUtc": "2026-12-15T04:20:11.5133333",
  "doctorName": "Dr. Kasun Fernando",
  "appointmentAt": "2026-12-15T09:30:00+05:30"
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found or not the doctor's own appointment.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```



### C.14 Online Video Consultation

Joining an online consultation through an external Zoom meeting link. Medora does not host, embed or record video.


#### <a id="48-post-apiappointmentsidjoin"></a>48. Join an online consultation

| Item | Value |
|---|---|
| Module | Online Video Consultation |
| HTTP method | `POST` |
| Relative path | `/api/appointments/{id}/join` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/join` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Patient, Doctor |
| Ownership / extra rules | Patient (own) or assigned doctor only; Admin cannot join. This endpoint has no request body; send an empty POST. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/OnlineConsultationEndpoints.cs` |

**Purpose.** Returns the external Zoom link to the appointment's patient or doctor while the join window is open (15 minutes before the start until 30 minutes after the scheduled end, by default). The join is audited. Opening the link is not proof of attendance.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | The link and window. Joining is allowed while payment is pending (`paymentStatus`). | `application/json` `JoinInfo` |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Patient, Doctor). | `application/problem+json` `ProblemDetails` |
| 404 | Not found or not the caller's appointment. | `application/problem+json` `ProblemDetails` |
| 409 | In-person, not Confirmed, too early (`code`: `join_not_open`), too late (`join_closed`) or no link yet (`no_link`); `opensAt`/`closesAt` are included for the window cases. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "appointmentId": 42,
  "url": "https://zoom.us/j/0000000000",
  "provider": "Zoom (external)",
  "opensAt": "2026-12-15T09:15:00+05:30",
  "closesAt": "2026-12-15T10:30:00+05:30",
  "paymentStatus": "Pending",
  "notice": "This opens an external Zoom meeting. Medora does not host or record the video."
}
```

**Error response example** (409, `application/problem+json`)

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "The doctor has not added the meeting link yet. Please try again shortly or contact the clinic.",
  "status": 409,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00",
  "code": "no_link",
  "opensAt": "2026-12-15T09:15:00+05:30",
  "closesAt": "2026-12-15T10:30:00+05:30"
}
```



### C.15 Meeting Link Management

Adding, reading and removing the external Zoom meeting link of an online consultation.


#### <a id="49-get-apiappointmentsidmeeting-link"></a>49. Get meeting-link details

| Item | Value |
|---|---|
| Module | Meeting Link Management |
| HTTP method | `GET` |
| Relative path | `/api/appointments/{id}/meeting-link` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/meeting-link` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/OnlineConsultationEndpoints.cs` |

**Purpose.** Returns whether an online consultation has a link, its host and when it was updated. The `url` is returned ONLY to the assigned doctor (each such read is audited); Admin always gets `url: null`.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `MeetingLinkInfo` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Not found or not the doctor's own appointment. | `application/problem+json` `ProblemDetails` |
| 409 | In-person appointment. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "appointmentId": 42,
  "hasLink": true,
  "host": "zoom.us",
  "updatedAt": "2026-12-14T16:05:00+05:30",
  "url": "https://zoom.us/j/0000000000"
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found or not the doctor's own appointment.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="50-put-apiappointmentsidmeeting-link"></a>50. Add or replace the Zoom meeting link

| Item | Value |
|---|---|
| Module | Meeting Link Management |
| HTTP method | `PUT` |
| Relative path | `/api/appointments/{id}/meeting-link` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/meeting-link` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | Assigned doctor or Admin. Rules: absolute HTTPS URL, host zoom.us or a subdomain, default port, no user info or fragment, path /j/{9–11 digits}, /w/{9–11 digits} or /my/{name}, max 500 characters. Medora does not generate links and does not call the Zoom API. |
| Request headers | `Content-Type: application/json`<br>`X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/OnlineConsultationEndpoints.cs` |

**Purpose.** Stores (encrypted) a Zoom meeting link created outside Medora and notifies the patient that the link is ready (the notification never contains the link).

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Request body** (`application/json`, schema `MeetingLinkRequest` — see [Data models](#h-data-models))

```json
{
  "url": "https://zoom.us/j/0000000000"
}
```

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Saved. `url` is echoed only to the doctor. | `application/json` `MeetingLinkInfo` |
| 400 | `errors.url`: not HTTPS, not a Zoom host, wrong path or unsafe characters. Or: Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `HttpValidationProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Not found or not the doctor's own appointment. | `application/problem+json` `ProblemDetails` |
| 409 | In-person appointment, or not Confirmed. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "appointmentId": 42,
  "hasLink": true,
  "host": "zoom.us",
  "updatedAt": "2026-12-14T16:05:00+05:30",
  "url": "https://zoom.us/j/0000000000"
}
```

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found or not the doctor's own appointment.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="51-delete-apiappointmentsidmeeting-link"></a>51. Remove the meeting link

| Item | Value |
|---|---|
| Module | Meeting Link Management |
| HTTP method | `DELETE` |
| Relative path | `/api/appointments/{id}/meeting-link` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/appointments/42/meeting-link` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | Assigned doctor or Admin. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Appointments/OnlineConsultationEndpoints.cs` |

**Purpose.** Deletes the stored link (if any). Links are also deleted automatically on cancellation, completion and no-show.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int32)` | Yes | Appointment ID (integer). |

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 204 | Removed (or there was none). | none |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |
| 404 | Not found or not the doctor's own appointment. | `application/problem+json` `ProblemDetails` |
| 409 | In-person appointment. | `application/problem+json` `ProblemDetails` |

**Successful response:** `204 No Content` (empty body).

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found or not the doctor's own appointment.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```



### C.16 Notification Management

In-app notifications (the Angular app polls these; SignalR is not implemented).


#### <a id="52-get-apinotifications"></a>52. List my notifications

| Item | Value |
|---|---|
| Module | Notification Management |
| HTTP method | `GET` |
| Relative path | `/api/notifications` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/notifications` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | Own notifications only. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Operations/OperationsEndpoints.cs` |

**Purpose.** Returns the caller's latest 100 notifications, newest first.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `unreadOnly` | query | `boolean` | No | `true` returns unread notifications only. |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Notifications. | `application/json` array of `NotificationDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
[
  {
    "id": 1205,
    "type": "AppointmentConfirmed",
    "title": "Appointment confirmed",
    "message": "Your online consultation MED-482915 with Dr. Kasun Fernando is confirmed for Tuesday, 15 December 2026 at 09:30 AM.",
    "appointmentId": 42,
    "isRead": false,
    "createdAt": "2026-12-10T11:40:02.1170000+05:30"
  }
]
```


#### <a id="53-get-apinotificationsunread-count"></a>53. Count my unread notifications

| Item | Value |
|---|---|
| Module | Notification Management |
| HTTP method | `GET` |
| Relative path | `/api/notifications/unread-count` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/notifications/unread-count` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Operations/OperationsEndpoints.cs` |

**Purpose.** Returns the number of unread notifications. The Angular shell polls this every 30 seconds.

**Parameters:** none.

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `UnreadCountResponse` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "count": 3
}
```


#### <a id="54-post-apinotificationsidread"></a>54. Mark a notification as read

| Item | Value |
|---|---|
| Module | Notification Management |
| HTTP method | `POST` |
| Relative path | `/api/notifications/{id}/read` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/notifications/42/read` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | This endpoint has no request body; send an empty POST. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Operations/OperationsEndpoints.cs` |

**Purpose.** Marks one of the caller's notifications as read.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `id` | path | `integer (int64)` | Yes | Notification ID (64-bit integer). |

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 204 | Success. No response body. | none |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 404 | Not found or not the caller's notification. | `application/problem+json` `ProblemDetails` |

**Successful response:** `204 No Content` (empty body).

**Error response example** (404, `application/problem+json`) — the `title` is the message from the source code for the situation; other situations with the same status have their own titles

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not found or not the caller's notification.",
  "status": 404,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```


#### <a id="55-post-apinotificationsread-all"></a>55. Mark all my notifications as read

| Item | Value |
|---|---|
| Module | Notification Management |
| HTTP method | `POST` |
| Relative path | `/api/notifications/read-all` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/notifications/read-all` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Any signed-in user |
| Ownership / extra rules | This endpoint has no request body; send an empty POST. |
| Request headers | `X-XSRF-TOKEN: <value of the XSRF-TOKEN cookie>`<br>Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Operations/OperationsEndpoints.cs` |

**Purpose.** Marks all of the caller's unread notifications as read.

**Parameters:** none.

**Request body:** none (send an empty body).

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 204 | Success. No response body. | none |
| 400 | Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request. | `application/problem+json` `ProblemDetails` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |

**Successful response:** `204 No Content` (empty body).



### C.17 Simulated Email and SMS

Log of SIMULATED email and SMS messages (no real delivery).


#### <a id="56-get-apimessages"></a>56. List simulated email and SMS messages

| Item | Value |
|---|---|
| Module | Simulated Email and SMS |
| HTTP method | `GET` |
| Relative path | `/api/messages` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/messages` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Admin |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Operations/OperationsEndpoints.cs` |

**Purpose.** Returns the latest 200 SIMULATED outbound messages. Bodies never contain verification, reset or invitation tokens, or meeting links.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `channel` | query | `string` | No | Optional: `Email` or `Sms` (case-insensitive). |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Messages. | `application/json` array of `MessageDto` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Admin). | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
[
  {
    "id": 88,
    "channel": "Email",
    "recipient": "nimal.perera@example.com",
    "subject": "Appointment confirmed – MED-482915",
    "body": "Dear Nimal, your online consultation with Dr. Kasun Fernando is confirmed for Tuesday, 15 December 2026 at 09:30 AM. Consultation fee: LKR 2,500.00. …",
    "status": "Sent",
    "provider": "Simulated",
    "createdAt": "2026-12-10T11:40:02.4500000+05:30"
  }
]
```



### C.18 Dashboard and Reporting

Role-specific dashboards and the database-driven report summary.


#### <a id="57-get-apidashboardpatient"></a>57. Get the patient dashboard

| Item | Value |
|---|---|
| Module | Dashboard and Reporting |
| HTTP method | `GET` |
| Relative path | `/api/dashboard/patient` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/dashboard/patient` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Patient |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Operations/OperationsEndpoints.cs` |

**Purpose.** Counts and the next upcoming appointment of the signed-in patient.

**Parameters:** none.

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `PatientDashboardResponse` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Patient). | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "firstName": "Nimal",
  "upcoming": 2,
  "completed": 1,
  "unreadNotifications": 3,
  "clinicTime": "2026-12-10T11:45:00.1234567+05:30",
  "nextAppointment": {
    "id": 42,
    "reference": "MED-482915",
    "status": "Confirmed",
    "startAt": "2026-12-15T09:30:00+05:30",
    "endAt": "2026-12-15T10:00:00+05:30",
    "reason": "Follow-up visit",
    "channel": "Online",
    "doctor": {
      "id": 1,
      "name": "Dr. Kasun Fernando",
      "specialization": "General Medicine",
      "title": "General Physician",
      "fee": 2500
    },
    "patient": {
      "id": 7,
      "name": "Nimal Perera",
      "email": "nimal.perera@example.com",
      "phone": "0771234567"
    },
    "paymentStatus": "Pending",
    "amountPaid": null,
    "paymentMethod": null,
    "checkedInAt": null,
    "cancelReason": null,
    "hasMedicalRecord": false,
    "canPatientChange": true,
    "consultationType": "Online",
    "hasMeetingLink": false,
    "joinOpensAt": "2026-12-15T09:15:00+05:30",
    "joinClosesAt": "2026-12-15T10:30:00+05:30"
  }
}
```


#### <a id="58-get-apidashboarddoctor"></a>58. Get the doctor dashboard

| Item | Value |
|---|---|
| Module | Dashboard and Reporting |
| HTTP method | `GET` |
| Relative path | `/api/dashboard/doctor` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/dashboard/doctor` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Operations/OperationsEndpoints.cs` |

**Purpose.** Today's appointments and counts for the signed-in doctor, including online consultations without a link.

**Parameters:** none.

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `DoctorDashboardResponse` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Doctor). | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "doctorId": 1,
  "firstName": "Kasun",
  "lastName": "Fernando",
  "specialization": "General Medicine",
  "todayTotal": 6,
  "waiting": 1,
  "completed": 2,
  "upcomingWeek": 14,
  "onlineToday": 2,
  "onlineWithoutLink": 1,
  "unreadNotifications": 4,
  "today": [
    {
      "id": 43,
      "reference": "MED-559102",
      "status": "Confirmed",
      "startAt": "2026-12-15T09:30:00+05:30",
      "endAt": "2026-12-15T10:00:00+05:30",
      "reason": "Follow-up visit",
      "channel": "Online",
      "doctor": {
        "id": 1,
        "name": "Dr. Kasun Fernando",
        "specialization": "General Medicine",
        "title": "General Physician",
        "fee": 2500
      },
      "patient": {
        "id": 7,
        "name": "Nimal Perera",
        "email": "nimal.perera@example.com",
        "phone": "0771234567"
      },
      "paymentStatus": "Pending",
      "amountPaid": null,
      "paymentMethod": null,
      "checkedInAt": null,
      "cancelReason": null,
      "hasMedicalRecord": false,
      "canPatientChange": true,
      "consultationType": "InPerson",
      "hasMeetingLink": false,
      "joinOpensAt": null,
      "joinClosesAt": null
    }
  ]
}
```


#### <a id="59-get-apidashboardadmin"></a>59. Get the Admin dashboard

| Item | Value |
|---|---|
| Module | Dashboard and Reporting |
| HTTP method | `GET` |
| Relative path | `/api/dashboard/admin` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/dashboard/admin` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Admin |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Operations/OperationsEndpoints.cs` |

**Purpose.** Clinic-wide counts for today, revenue from (simulated and cash) payments today, and today's appointments.

**Parameters:** none.

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `AdminDashboardResponse` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Admin). | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "clinicTime": "2026-12-10T11:45:00.1234567+05:30",
  "total": 18,
  "awaitingArrival": 7,
  "onlineToday": 3,
  "onlineWithoutLink": 1,
  "checkedIn": 2,
  "completed": 5,
  "cancelled": 1,
  "unpaid": 9,
  "revenueToday": 17500,
  "activeDoctors": 4,
  "patients": 23,
  "today": [
    {
      "id": 43,
      "reference": "MED-559102",
      "status": "Confirmed",
      "startAt": "2026-12-15T09:30:00+05:30",
      "endAt": "2026-12-15T10:00:00+05:30",
      "reason": "Follow-up visit",
      "channel": "Online",
      "doctor": {
        "id": 1,
        "name": "Dr. Kasun Fernando",
        "specialization": "General Medicine",
        "title": "General Physician",
        "fee": 2500
      },
      "patient": {
        "id": 7,
        "name": "Nimal Perera",
        "email": "nimal.perera@example.com",
        "phone": "0771234567"
      },
      "paymentStatus": "Pending",
      "amountPaid": null,
      "paymentMethod": null,
      "checkedInAt": null,
      "cancelReason": null,
      "hasMedicalRecord": false,
      "canPatientChange": true,
      "consultationType": "InPerson",
      "hasMeetingLink": false,
      "joinOpensAt": null,
      "joinClosesAt": null
    }
  ]
}
```


#### <a id="60-get-apireportssummary"></a>60. Get the report summary

| Item | Value |
|---|---|
| Module | Dashboard and Reporting |
| HTTP method | `GET` |
| Relative path | `/api/reports/summary` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/reports/summary?from=2026-12-01&to=2026-12-31` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | Doctors only see their own appointments and schedules. `payments` is filled for Admin only (`null` for doctors). |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Operations/OperationsEndpoints.cs` |

**Purpose.** Appointment statistics for a date range: by status, doctor, channel and consultation type, patient activity, and doctor schedules.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `from` | query | `string (date)` | No | First day (yyyy-MM-dd, clinic time). Default: today − 30 days. |
| `to` | query | `string (date)` | No | Last day, inclusive (yyyy-MM-dd, clinic time). Default: today + 30 days. |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | Success. | `application/json` `ReportSummaryResponse` |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |

**Successful response example** (200)

```json
{
  "from": "2026-11-10T00:00:00+05:30",
  "to": "2027-01-09T00:00:00+05:30",
  "total": 3,
  "byStatus": [
    {
      "status": "Confirmed",
      "count": 1
    },
    {
      "status": "CheckedIn",
      "count": 0
    },
    {
      "status": "Completed",
      "count": 1
    },
    {
      "status": "Cancelled",
      "count": 1
    },
    {
      "status": "NoShow",
      "count": 0
    }
  ],
  "byDoctor": [
    {
      "doctorId": 1,
      "doctor": "Dr. Kasun Fernando",
      "specialization": "General Medicine",
      "total": 3,
      "completed": 1,
      "cancelled": 1,
      "noShow": 0,
      "revenue": 2500
    }
  ],
  "patientActivity": [
    {
      "patientId": 7,
      "patient": "Nimal Perera",
      "visits": 1,
      "booked": 3,
      "cancelled": 1,
      "noShow": 0,
      "lastAppointment": "2026-12-15T09:30:00+05:30"
    }
  ],
  "payments": {
    "currency": "LKR",
    "collected": 2500,
    "refunded": 0,
    "byMethod": [
      {
        "method": "Cash",
        "count": 1,
        "amount": 2500
      }
    ],
    "failedAttempts": 0,
    "unpaidAppointments": 1
  },
  "byChannel": [
    {
      "channel": "Online",
      "count": 2
    },
    {
      "channel": "Reception",
      "count": 1
    }
  ],
  "byConsultationType": [
    {
      "type": "InPerson",
      "count": 2,
      "completed": 1
    },
    {
      "type": "Online",
      "count": 1,
      "completed": 0
    }
  ],
  "schedules": [
    {
      "doctorId": 1,
      "doctor": "Dr. Kasun Fernando",
      "day": "Monday",
      "start": "09:00",
      "end": "12:00",
      "slotMinutes": 30
    }
  ]
}
```



### C.19 CSV Export

Appointment report as a CSV file.


#### <a id="61-get-apireportsappointmentscsv"></a>61. Export appointments as CSV

| Item | Value |
|---|---|
| Module | CSV Export |
| HTTP method | `GET` |
| Relative path | `/api/reports/appointments.csv` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/reports/appointments.csv?from=2026-12-01&to=2026-12-31` |
| Authentication | Required: `Medora.Auth` cookie from sign-in |
| Allowed roles | Doctor, Admin |
| Ownership / extra rules | Doctors only export their own appointments. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Operations/OperationsEndpoints.cs` |

**Purpose.** Downloads `medora-appointments-yyyyMMdd.csv` (UTF-8 with BOM, CRLF). Columns: Reference, Date, Time, Doctor, Specialization, Patient, Status, Channel, ConsultationType, Payment, AmountLKR. Meeting links are never exported; cells are protected against spreadsheet formula injection.

**Parameters**

| Name | In | Type | Required | Description |
|---|---|---|---|---|
| `from` | query | `string (date)` | No | First day (yyyy-MM-dd, clinic time). Default: today − 30 days. |
| `to` | query | `string (date)` | No | Last day, inclusive (yyyy-MM-dd, clinic time). Default: today + 30 days. |

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | CSV file. | `text/csv` file |
| 401 | Not signed in, session expired, or the account was deactivated. | `application/problem+json` `ProblemDetails` |
| 403 | Signed in but not in an allowed role (Doctor, Admin). | `application/problem+json` `ProblemDetails` |

**Successful response example** (200, `Content-Type: text/csv`, `Content-Disposition: attachment; filename=medora-appointments-20261201.csv`)

```csv
Reference,Date,Time,Doctor,Specialization,Patient,Status,Channel,ConsultationType,Payment,AmountLKR
"MED-482915",2026-12-15,09:30,"Dr. Kasun Fernando","General Medicine","Nimal Perera",Confirmed,Online,Online,Pending,
"MED-559102",2026-12-15,10:00,"Dr. Kasun Fernando","General Medicine","Sita Fernando",Completed,Reception,InPerson,Cash,2500.00
```



### C.20 System Health

Service and database health for local checks.


#### <a id="62-get-apihealth"></a>62. Get service and database health

| Item | Value |
|---|---|
| Module | System Health |
| HTTP method | `GET` |
| Relative path | `/api/health` (through the Angular proxy: same path on http://localhost:4200) |
| Full example URL | `https://localhost:7149/api/health` |
| Authentication | Not required |
| Allowed roles | Anyone (anonymous) |
| Ownership / extra rules | None beyond the role check. |
| Request headers | Cookies are sent automatically by the browser (`Medora.Auth`, `Medora.Antiforgery`) |
| Source file | `backend/Medora.Api/Features/Health/HealthEndpoints.cs` |

**Purpose.** Checks the SQL Server connection, compatibility level and pending EF Core migrations. Exposes no personal data.

**Parameters:** none.

**Responses**

| Status | Meaning | Body |
|---|---|---|
| 200 | `Healthy` (no pending migrations) or `Degraded` (pending migrations). | `application/json` `HealthResponse` |
| 503 | `Unhealthy`: the database cannot be reached. | `application/json` `HealthResponse` |

**Successful response example** (200)

```json
{
  "status": "Healthy",
  "service": "Medora.Api",
  "clinicTime": "2026-12-10T11:45:00.1234567+05:30",
  "timeZone": "Asia/Colombo",
  "database": {
    "canConnect": true,
    "name": "MedoraDev",
    "compatibilityLevel": 150,
    "serverVersion": "15.0.4382.1",
    "pendingMigrations": 0
  }
}
```


<a id="dev-mailbox"></a>

### C.21 Development Mailbox (DEVELOPMENT ONLY)

#### 63. Development mailbox (simulated emails)

| Item | Value |
|---|---|
| Module | Development Mailbox — **development-only, not part of the application API, excluded from OpenAPI** |
| HTTP method | `GET` |
| Relative path | `/api/dev/mailbox` |
| Full example URL | `https://localhost:7149/api/dev/mailbox?to=nimal.perera@example.com` |
| Exists when | Environment is `Development` **and** `DevMailbox:Enabled = true` (set in `appsettings.Development.json`). In any other environment the route does not exist |
| Authentication | Not required, but it answers **only requests from the local machine (loopback)**; others get `404` |
| Source file | `backend/Medora.Api/Program.cs` |

**Purpose.** Shows the latest 50 simulated emails, including their one-time verification, reset and invitation links. This
lets the email workflows be demonstrated without a mail server. The emails are kept in memory only (at most 200), never in
the database or the logs, and they disappear when the API restarts.

**Parameters:** `to` (query, optional): filter by recipient email (case-insensitive).

**Response 200**
```json
{
  "notice": "DEVELOPMENT MAILBOX — simulated emails, never delivered. Not available in production.",
  "messages": [
    { "id": "5d1c6c1e-2b0f-4f7a-9a3e-8c2d1b0a9f8e", "sentAtUtc": "2026-12-10T06:10:03.4410000Z", "to": "nimal.perera@example.com",
      "subject": "Verify your Medora email address",
      "body": "Hello Nimal,\n\nPlease verify your email address to activate your Medora account:\nhttp://localhost:4200/verify-email?userId=…&token=…\n\nThis link expires in 24 hours." }
  ]
}
```
`sentAtUtc` is created with `DateTime.UtcNow` and keeps its UTC kind, so it is written with a `Z` suffix (unlike database
values). Never share the mailbox output: the links work.

---

## D. MEDORA business rules

### D.1 Authentication and user management
- **Patient self-registration:**
  - `POST /api/auth/register` always creates a **Patient**; there is no role field.
  - The reply is a generic `202` whether or not the email exists, which prevents account enumeration.
  - A SIMULATED verification email is logged; the link itself appears only in the development mailbox.
- **Email verification:**
  - `POST /api/auth/confirm-email` takes the `userId` and `token` from the link. The link expires after 24 hours (default).
  - The patient cannot sign in until the email is verified.
  - Resending is throttled to once per 60 seconds per address (default), silently.
- **Login and logout:**
  - Login checks the password with lockout enabled (5 attempts, 15 minutes).
  - An unverified email is revealed **only when the password is correct**.
  - A deactivated account gets `403` (`account_deactivated`).
  - Logout clears the cookie and issues a new anonymous antiforgery token.
- **Password reset:**
  - `POST /api/auth/forgot-password` returns a generic `202`. A reset email is sent only to verified, active accounts; the
    link is valid for 1 hour (default).
  - `POST /api/auth/reset-password` sets the new password, makes the token unusable, clears any lockout and signs out all
    existing sessions (security-stamp rotation).
- **Change password:** `POST /api/auth/change-password` needs the current password and refreshes the session cookie.
- **Profile management:**
  - Patients use `GET/PUT /api/patients/me`; they cannot change their email.
  - Doctors use `GET /api/doctors/me` and `PUT /api/doctors/{id}` (their own name, phone, qualifications, experience and bio).
  - Only Admin changes a doctor's fee, room and specialization.
- **Admin-only doctor account creation:**
  - `POST /api/doctors/invitations` creates the doctor account **without any password**; the request has no password field.
  - Until the doctor activates the account, it has no password and an unverified email, so it cannot sign in or reset a password.
- **Doctor invitation and activation:**
  - `POST /api/auth/accept-invitation` verifies the single-use token (expiry 72 hours by default), confirms the email and sets
    the doctor's own password in one save.
  - `POST /api/doctors/{id}/invitations/resend` rotates the security stamp, so all earlier invitation links stop working (D19).
- **Account deactivation:**
  - `POST /api/users/{userId}/deactivate` (Admin) sets `IsActive = false` and rotates the security stamp.
  - Existing sessions are rejected on their next request (`401`), and the account cannot sign in.
  - Deactivated doctors disappear from search, profile and slot endpoints and cannot be booked.
  - Admin accounts cannot be deactivated through the API.

### D.2 Appointment management
- **Appointment types:** `consultationType` is `InPerson` (the default) or `Online`. Online booking is refused with `409`
  (`code: "online_unavailable"`) when `Clinic:OnlineConsultationEnabled` is false. `GET /api/clinic/features` tells the
  UI in advance.
- **Doctor availability and slots:**
  - Weekly sessions (`dayOfWeek` 0–6, quarter-hour times, slot length 15/30/45/60 minutes) generate the slots.
  - A slot is unavailable when it is in the past, inside a leave period or overlaps an existing appointment that occupies time
    (Confirmed, CheckedIn, Completed or NoShow; cancelled appointments free their slot).
  - `GET /api/doctors/{id}/slots?date=…` returns the day's slots with `available` true or false.
- **Double-booking prevention:**
  - Booking and rescheduling run in a **serializable transaction**.
  - Each appointment occupies 15-minute **time blocks**, protected by unique indexes for the doctor
    (`UX_TimeBlocks_Doctor`) and the patient (`UX_TimeBlocks_Patient`). This blocks overlapping intervals, not just
    identical start times, even under concurrency.
  - A clash returns `409`, for example "This time slot was just booked by someone else…" or "The patient already has another
    appointment at this time."
- **Confirmation:** a successful booking is immediately `Confirmed`. There is no pending state, and **payment is not
  required for confirmation**. The patient and the doctor get in-app notifications; the patient gets a SIMULATED email.
- **Cancellation:**
  - Only `Confirmed` appointments can be cancelled.
  - Patients can cancel only **up to 2 hours before the start** (`Clinic:PatientChangeCutoffHours`); Admin can cancel at any time.
  - Cancelling frees the slot, deletes any meeting link and marks any successful payment as `Refunded` (simulated).
- **Rescheduling:**
  - Only `Confirmed` appointments, with the same 2-hour cut-off for patients, to another free slot of the **same doctor**.
  - The old time blocks are released and the new ones occupied inside the same serializable transaction.
  - Online consultations keep their meeting link, and the doctor is asked to update the Zoom meeting.
- **Physical check-in:** Admin only. The appointment must be in-person, `Confirmed` and on the appointment day (clinic time).
  Online consultations never need check-in (`409`).
- **Consultation completion:** only the appointment's doctor, only from `Confirmed` or `CheckedIn`, and only after the
  consultation notes are saved. Completion deletes any meeting link.
- **No-show:** Doctor (own appointments) or Admin, only for a `Confirmed` appointment after its start time. It deletes any
  meeting link.
- **Status transitions** (`status`):

| From | To | Who | Endpoint |
|---|---|---|---|
| (new) | `Confirmed` | Patient (own) or Admin (for a patient) | `POST /api/appointments` |
| `Confirmed` | `Confirmed` (new time) | Patient (own, before the cut-off) or Admin | `POST …/{id}/reschedule` |
| `Confirmed` | `CheckedIn` | Admin (in-person only, on the day) | `POST …/{id}/check-in` |
| `Confirmed` or `CheckedIn` | `Completed` | The appointment's doctor, notes saved | `POST …/{id}/complete` |
| `Confirmed` | `Cancelled` | Patient (own, before the cut-off) or Admin | `POST …/{id}/cancel` |
| `Confirmed` | `NoShow` | Doctor (own) or Admin, after the start time | `POST …/{id}/no-show` |

  `Completed`, `Cancelled` and `NoShow` are final. Every change is recorded in the appointment status history.
- **Other appointment fields:**
  - `channel` is `Online` when the patient booked in the app and `Reception` when an Admin booked. It is **not** the
    consultation type.
  - `canPatientChange` tells the UI whether the patient may still cancel or reschedule.
- **Reminders:**
  - A background service sends in-app reminders plus SIMULATED email and SMS 24 h and 2 h before (idempotent).
  - Admin can also send one immediately with `POST …/{id}/reminders`.
  - Online reminders explain how to join but never contain the link.

### D.3 Payment management (SIMULATED)
- No real payment gateway is implemented and **no card data is collected**.
- `POST …/{id}/payments/simulated` (Patient, own appointment) takes `{ "outcome": "success" | "fail" }` and records a payment of
  the doctor's consultation fee in LKR, with a reference `SIM-<16 hex digits>`:
  - `fail` records a failed attempt and returns `402` ("No money was taken").
  - Failures can be retried, or the patient can pay at reception.
- `POST …/{id}/payments/cash` (Admin) records a cash payment at reception (`CASH-…`).
- **Payment is separate from confirmation:** it never changes the appointment status. Online consultations can be joined
  while payment is `Pending`; the join response shows the payment status.
- **Only one successful payment** per appointment (unique index `UX_Payments_OneSucceeded`). Cancelled or no-show
  appointments cannot be paid (`409`).
- **Payment status in `AppointmentDto.paymentStatus`** (derived):

| Value | When |
|---|---|
| `Paid` | There is a successful payment |
| `Refunded` | A successful payment was refunded on cancellation |
| `Not required` | Cancelled without any payment |
| `Pending` | Otherwise |

  `paymentMethod` is `SimulatedCard` or `Cash`. The stored payment records use `Pending`, `Succeeded`, `Failed`,
  `Cancelled` and `Refunded`.

### D.4 Medical records and privacy
- **Patient-visible consultation summary:** complaint, diagnosis, treatment, prescription and follow-up date. Patients read it
  with `GET /api/appointments/{id}/medical-record` for their own appointments; `notes` is always `null` for them.
- **Doctor consultation notes:** `PUT /api/appointments/{id}/medical-record`, only by the appointment's doctor, from the
  appointment day onwards, not for cancelled or no-show appointments.
- **Confidential private notes (`notes`):**
  - Returned only to the doctor who wrote them.
  - In `GET /api/patients/{patientId}/history`, other doctors of the same patient see the clinical summary with `notes: null` (D21).
- **Admin cannot access medical records:** the medical-record endpoints do not allow the Admin role (`403`), and no other
  endpoint returns medical content.
- **Ownership:** a doctor may read the history only of patients who have (or had) an appointment with them (`403` otherwise).
- **Audit:** every read, write and history access is written to the audit log (user, action, entity, IP address; UTC time).
- **Encryption:** complaint, diagnosis, treatment, prescription and notes are encrypted in the database with ASP.NET Core
  Data Protection, as is the patient NIC.

### D.5 Online video consultation (external Zoom links, decision D17)
- **Booking:** `POST /api/appointments` with `"consultationType": "Online"`. Online consultations occupy the doctor's time
  exactly like in-person visits.
- **Meeting-link submission:**
  - The assigned doctor or an Admin creates the meeting **in Zoom** and stores its link with
    `PUT /api/appointments/{id}/meeting-link`.
  - Medora does not generate links and does not call the Zoom API.
  - The appointment must be online and `Confirmed`.
- **Validation:**
  - An absolute **HTTPS** URL on host `zoom.us` or a subdomain (`Clinic:MeetingLinkAllowedHosts`).
  - Default port, no user name or password part, no fragment.
  - Path `/j/<9–11 digits>`, `/w/<9–11 digits>` or `/my/<name>`.
  - Safe query characters only, at most 500 characters.
  - Error messages never repeat the URL.
- **Storage:** the link is encrypted with Data Protection. It never appears in appointment lists or DTOs (only
  `hasMeetingLink`), notifications, emails, reports, CSV, audit rows or logs.
- **Who sees the link:**
  - `GET …/meeting-link` returns the `url` only to the **assigned doctor** (audited).
  - Admin gets only `hasLink`, `host` and `updatedAt`.
  - Patients and doctors receive the link from `POST …/join`.
- **Join time restriction (verified in the code):** joining opens **15 minutes before the start**
  (`Clinic:OnlineJoinOpensMinutesBefore`) and closes **30 minutes after the scheduled end**
  (`Clinic:OnlineJoinClosesMinutesAfterEnd`). Outside the window the API returns `409` with `join_not_open` or
  `join_closed` plus `opensAt`/`closesAt`; without a link it returns `no_link`.
- **Who can join:** the appointment's **patient** or **assigned doctor** only. Admin cannot join (`403`). Every join is audited.
- **No physical check-in** for online consultations.
- **Link removal:** the link is deleted when the appointment is **cancelled, completed or marked no-show**, or manually with
  `DELETE …/meeting-link`.
- **Not claimed:** Medora does **not** embed, host or record video. Opening a link is **not proof of attendance**.

### D.6 Notifications and simulated messages
- In-app notifications are stored in the database:
  - `GET /api/notifications`
  - `GET /api/notifications/unread-count`
  - `POST /api/notifications/{id}/read`
  - `POST /api/notifications/read-all`
- **Polling:** the Angular shell polls `unread-count` **every 30 seconds**. **SignalR is not implemented.** The dev proxy
  forwards `/hubs` for possible future use, but the API maps no hub.
- **Notification `type` values:**
  - `AppointmentConfirmed`, `AppointmentBooked`, `AppointmentRescheduled`, `AppointmentCancelled`
  - `PatientCheckedIn`, `AppointmentCompleted`, `AppointmentReminder`
  - `PaymentReceived`, `PaymentFailed`
  - `MeetingLinkReady`
- **Email and SMS are SIMULATED.** `SimulatedEmailSender` and `SimulatedSmsSender` write to the database message log
  (`GET /api/messages`, Admin):
  - `provider` is always `Simulated` and `status` is `Sent`.
  - The stored bodies never contain verification, reset or invitation tokens, or meeting links.

---

## E. URLs and environment configuration

### E.1 Local URLs (verified in `launchSettings.json`, `proxy.conf.json` and `scripts/_common.ps1`)
| Item | URL | Source |
|---|---|---|
| Backend HTTPS (profile `https`, used by `scripts/start.ps1`) | **https://localhost:7149** | `backend/Medora.Api/Properties/launchSettings.json` |
| Backend HTTP (both profiles) | http://localhost:5116 (redirects to HTTPS when the `https` profile runs; the auth and antiforgery cookies are `Secure`, so sign-in needs HTTPS) | same |
| Angular frontend | **http://localhost:4200** | `frontend/proxy.conf.json`, `npm.cmd start` |
| Swagger UI | **https://localhost:7149/swagger** (Development only) | `MedoraOpenApi.UseMedoraSwaggerUi` |
| OpenAPI JSON | **https://localhost:7149/openapi/v1.json** (Development only) | `app.MapOpenApi()` in `Program.cs` |
| API base path | `/api` | `Program.cs` (`app.MapGroup("/api")`) |
| Health check | https://localhost:7149/api/health | `HealthEndpoints.cs` |
| Production URL | **None. Medora is not deployed.** | — |

### E.2 Direct backend URLs versus Angular proxy paths
- **Angular code always uses relative paths** such as `/api/appointments`. The Angular dev server proxies `/api` and
  `/hubs` to `https://localhost:7149` (`secure: false`, so the untrusted development certificate is accepted). The
  browser therefore talks to one origin only: same-origin requests, no CORS, and no CORS policy is configured.
- **Direct backend URLs** (`https://localhost:7149/api/...`) are for Swagger UI, `curl.exe` and tests.
- Browser cookies belong to the **host**, not the port. Signing in through Swagger UI on `https://localhost:7149` and through
  the app on `http://localhost:4200` in the same browser profile **shares one session**. Use separate browser profiles or
  InPrivate windows to test two roles at once.

### E.3 Development environment requirements
- Windows with the **.NET 10 SDK**, **Node.js** (`npm.cmd` / `npx.cmd`; no global Angular CLI) and **SQL Server LocalDB 2019**
  (`(localdb)\MSSQLLocalDB`).
- **HTTPS development certificate:** `dotnet dev-certs https` creates it (`scripts/setup.ps1` does this). If it is not
  trusted on a PC, opening https://localhost:7149/swagger shows a browser certificate warning; choose
  *Advanced → Continue to localhost* for that browser session. `dotnet dev-certs https --trust` removes the warning but
  changes Windows certificate trust, so each member decides for their own PC (it is not required).
- **Database:**
  - Connection string `ConnectionStrings:Medora` in `appsettings.Development.json` points at LocalDB database `MedoraDev`
    with Windows authentication (no password).
  - Migrations are applied by `scripts/setup.ps1`.
  - Integration tests use `MedoraTest` only, and refuse to run against any other database.
- **Secrets:**
  - The demo password comes from .NET **user-secrets** (`DemoData:Password`) and is never committed.
  - Data Protection keys live in `%LOCALAPPDATA%\Medora\keys`. No connection credentials, secrets or keys appear in this
    document or in the repository.
- **Development-only configuration** (`appsettings.Development.json`):
  - `DevMailbox:Enabled = true`
  - `DemoData:SeedOnStartup = true`: idempotent, fictional demo data with dates relative to today
  - `Reminders:IntervalSeconds = 120`
- **Authentication and antiforgery:** HTTPS is required (the cookies are `Secure`); see A.6 and A.8.
- **Start the system** in a normal PowerShell or VS Code terminal, **not inside Claude Desktop** (it redirects AppData):
  `.\scripts\start.ps1`, or `dotnet run --project backend/Medora.Api --launch-profile https` plus `npm.cmd --prefix frontend start`.

---

## F. Using Swagger UI with cookie authentication and antiforgery

**How it works.**
- Swagger UI is served by the API itself at `https://localhost:7149/swagger`, the **same origin** as the API. Therefore:
  - the browser stores and sends the HttpOnly `Medora.Auth` cookie automatically after you sign in through Swagger UI;
  - a small **request interceptor** (in `MedoraOpenApi.cs`) copies the readable `XSRF-TOKEN` cookie into the
    `X-XSRF-TOKEN` header, exactly as Angular does.
- The interceptor acts **only** on POST, PUT, PATCH and DELETE requests to same-origin `/api/` URLs. It never reads the
  authentication cookie (JavaScript cannot), stores nothing and contains no credentials or tokens.
- Nothing was disabled or bypassed: every endpoint keeps its authentication, roles, ownership checks and antiforgery validation.

> **About the Authorize button.** The document describes the real schemes: `medoraCookie` (cookie `Medora.Auth`) and
> `xsrfHeader` (header `X-XSRF-TOKEN`). Swagger UI's **Authorize button cannot sign you in** to Medora, because it cannot
> create the HttpOnly cookie. **You do not need it.** Sign in with the login endpoint as described below.

### F.1 Step-by-step procedure
1. Start the API in the Development environment (`.\scripts\start.ps1`). Open **https://localhost:7149/swagger** and accept
   the development-certificate warning if it appears.
2. **Obtain the antiforgery token:** open *Authentication and Authorization → GET /api/auth/antiforgery* → **Execute** →
   expect `204`. The browser now has the `Medora.Antiforgery` and `XSRF-TOKEN` cookies.
3. **Log in:** *POST /api/auth/login*, with a body such as
   `{ "email": "reception@medora.example", "password": "<demo password>", "rememberMe": false }` → **Execute** →
   expect `200` and `"role": "Admin"`.
   - The demo accounts are listed in `docs/demo-guide.md`.
   - The demo password is the one your team set with user-secrets. **Never type a real password, and never paste it into documents.**
4. **The session is now kept by the browser:** every following call sends the cookie. Login issued a fresh `XSRF-TOKEN`
   for the new session, and the interceptor sends it automatically.
5. **Test the endpoints of the signed-in role** (see F.2), for example *GET /api/auth/me* → `200`.
6. **Log out:** *POST /api/auth/logout* → `204`. Then repeat step 3 with another demo account to switch roles.
   - Step 2 is only needed again after a page reload if the `XSRF-TOKEN` cookie has gone.
   - If a request returns `400` with `code: "antiforgery"`, run step 2 again.
7. **Check that rejection still works:**
   - Signed out, *GET /api/appointments* → `401`.
   - Signed in as Patient, *GET /api/dashboard/admin* → `403`.
   - As Admin, *GET /api/appointments/{id}/medical-record* → `403`.
   - As Patient, an ID that belongs to another patient → `404`.
   - From a terminal, `curl.exe -k -i -X POST https://localhost:7149/api/auth/logout` (no antiforgery header) → `400`
     with `"code":"antiforgery"`.

### F.2 What to try for each role (fictional demo data)
| Role | Demo account | Suggested calls |
|---|---|---|
| **Patient** | `nimal.raj@medora.example` | `GET /api/dashboard/patient` → `GET /api/doctors` → `GET /api/doctors/1/slots?date=<a working day>` → `POST /api/appointments` with a free `startAt` → `POST /api/appointments/{id}/payments/simulated` (`{"outcome":"success"}`) → `POST /api/appointments/{id}/cancel` |
| **Doctor** | `kasun.fernando@medora.example` | `GET /api/dashboard/doctor` → `GET /api/doctors/me` → `GET /api/doctors/{id}/sessions` → `PUT /api/appointments/{id}/medical-record` → `POST /api/appointments/{id}/complete`; for an online appointment `PUT /api/appointments/{id}/meeting-link` with `https://zoom.us/j/0000000000` (fictional) |
| **Admin** | `reception@medora.example` | `GET /api/dashboard/admin` → `GET /api/patients` → `POST /api/appointments` with `patientId` → `POST /api/appointments/{id}/check-in` (in-person, today) → `POST /api/appointments/{id}/payments/cash` → `GET /api/reports/summary` → `GET /api/messages` |

Swagger UI calls **change real data in `MedoraDev`** (bookings, payments, notes). Use only fictional data. Never store a real
Zoom link: use an obviously fictional one such as `https://zoom.us/j/0000000000`.

---

## G. Angular frontend integration guide

The patterns below are the ones the existing app already uses: `frontend/src/app/app.config.ts`,
`core/auth.service.ts`, `core/http.ts`, `layout/app-shell.ts` and the feature pages. **Do not store any token in
`localStorage` or `sessionStorage`: Medora has no JWT.** The session is the HttpOnly cookie, which Angular never sees.

### G.1 HttpClient set-up (already in `app.config.ts`)
```ts
provideHttpClient(
  withFetch(),
  withXsrfConfiguration({ cookieName: 'XSRF-TOKEN', headerName: 'X-XSRF-TOKEN' }), // sends X-XSRF-TOKEN on POST/PUT/PATCH/DELETE
  withInterceptors([apiInterceptor]),                                               // 401 → login page; antiforgery 400 → refresh + retry once
),
provideAppInitializer(() => inject(AuthService).init()),                            // GET /api/auth/antiforgery, then GET /api/auth/me
```
Always call **relative URLs** (`/api/...`). The dev proxy keeps every request same-origin, so cookies and the XSRF token work
without CORS.

### G.2 GET requests
```ts
private readonly http = inject(HttpClient);

loadUpcoming(): Promise<Appointment[]> {
  const params = new HttpParams().set('scope', 'upcoming');
  return firstValueFrom(this.http.get<Appointment[]>('/api/appointments', { params }));
}

loadSlots(doctorId: number, date: string /* yyyy-MM-dd */): Promise<Slot[]> {
  return firstValueFrom(this.http.get<Slot[]>(`/api/doctors/${doctorId}/slots`, { params: { date } }));
}
```

### G.3 POST requests with JSON and authentication
```ts
// Sign in: the server sets the HttpOnly cookie and a fresh XSRF-TOKEN; Angular adds X-XSRF-TOKEN automatically.
async login(email: string, password: string, rememberMe: boolean): Promise<Me> {
  const me = await firstValueFrom(this.http.post<Me>('/api/auth/login', { email, password, rememberMe }));
  this.user.set(me);                 // keep only the user profile and role in memory (a signal), never a token
  return me;
}

async logout(): Promise<void> {
  try { await firstValueFrom(this.http.post('/api/auth/logout', {})); } catch { /* already signed out */ }
  this.clear();                      // clears the user and fetches a new anonymous XSRF token
}
```

### G.4 Role-based access in the UI
The `role` from `/api/auth/login` or `/api/auth/me` (`'Patient' | 'Doctor' | 'Admin'`) drives the route guards
(`core/guards.ts`) and the navigation (`layout/nav-items.ts`). **These are conveniences only:** the server enforces every role
and ownership rule. A hidden button must never be the only protection.

### G.5 Handling status codes, validation errors and loading states
```ts
loading = signal(false);
error = signal<string | null>(null);

async save(): Promise<void> {
  this.loading.set(true); this.error.set(null);
  try {
    await firstValueFrom(this.http.put('/api/patients/me', this.form.getRawValue()));
    this.msg.success('Profile saved.');
  } catch (err) {
    // problemMessage() (core/http.ts) turns ProblemDetails / ValidationProblem into one sentence:
    // status 0 → API not reachable; 429 → wait a minute; errors{} → joined field messages; otherwise body.title.
    this.error.set(problemMessage(err));
  } finally {
    this.loading.set(false);
  }
}
```
| Status | What the app should do |
|---|---|
| `400` with `errors` | Show the field messages (keys are the camelCase property names) |
| `400` with `code: "antiforgery"` | Handled by `apiInterceptor`: refresh the token and retry once |
| `401` | Handled by `apiInterceptor`: clear the user and go to `/login?expired=1` (session expired or account deactivated) |
| `403` | Show "not allowed". For login, check `code` (`email_not_confirmed` → offer "resend verification"; `account_deactivated`) |
| `404` | Show "not found". This includes another user's appointment |
| `409` | Show `title` (business rule: slot taken, cut-off passed, wrong status, join window); for join, use `code`, `opensAt`, `closesAt` |
| `402` | Simulated payment declined: show `title` and allow a retry or paying at reception |
| `423` / `429` | Locked account / too many attempts: show `title` and ask the user to wait |

### G.6 Appointment booking
```ts
const body = { doctorId: 1, startAt: slot.startAt, reason: 'Follow-up visit', consultationType: 'Online' }; // startAt must be a slot from /slots
try {
  const created = await firstValueFrom(this.http.post<Appointment>('/api/appointments', body)); // 201, status "Confirmed"
  this.router.navigate(['/patient/appointments']);
} catch (err) {
  if (err instanceof HttpErrorResponse && err.status === 409 && err.error?.code === 'online_unavailable') { /* offer in-person */ }
  else this.error.set(problemMessage(err)); // e.g. "This time slot was just booked by someone else. Please choose another time."
}
```
An Admin booking a walk-in adds `patientId` to the same body.

### G.7 Cancellation and rescheduling
```ts
await firstValueFrom(this.http.post(`/api/appointments/${a.id}/cancel`, { reason: 'Cancelled by patient' }));
await firstValueFrom(this.http.post<Appointment>(`/api/appointments/${a.id}/reschedule`, { startAt: slot.startAt }));
```
Show the actions only when `appointment.canPatientChange` is `true` for patients. The server re-checks the 2-hour cut-off
and returns `409` if it has passed.

### G.8 Payment processing (simulated)
```ts
try {
  const paid = await firstValueFrom(this.http.post<Appointment>(`/api/appointments/${a.id}/payments/simulated`, { outcome: 'success' }));
  // paid.paymentStatus === 'Paid', paid.paymentMethod === 'SimulatedCard'
} catch (err) {
  if (err instanceof HttpErrorResponse && err.status === 402) this.error.set('Simulated payment declined. No money was taken.');
}
```
Always label the payment screen **SIMULATED**, and never collect card numbers. Payment does not change `status`.

### G.9 Joining an online consultation
```ts
try {
  const info = await firstValueFrom(this.http.post<JoinInfo>(`/api/appointments/${a.id}/join`, {}));
  window.open(info.url, '_blank', 'noopener,noreferrer');   // external Zoom meeting; Medora does not host the video
} catch (err) {
  if (err instanceof HttpErrorResponse && err.status === 409) {
    // err.error.code: 'join_not_open' | 'join_closed' | 'no_link' (+ opensAt / closesAt for the window cases)
    this.error.set(problemMessage(err));
  }
}
```
Use `joinOpensAt` and `joinClosesAt` from `AppointmentDto` to enable the Join button (the existing UI refreshes its clock
every 30 seconds). The server decides. Never store, log or display the URL anywhere else.

### G.10 Notifications (polling)
```ts
const timer = setInterval(() => this.loadUnread(), 30_000);                 // layout/app-shell.ts
this.http.get<{ count: number }>('/api/notifications/unread-count').subscribe(r => this.unread.set(r.count));
```

---

## H. Data models

Generated from the OpenAPI component schemas (the exact JSON property names). "Required: Yes" in a response model means the
property is always present; it may still be `null` if its type allows that. Request constraints come from the DataAnnotations
on the request classes and are validated on the server.

### AcceptInvitationRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `userId` | `string` | Yes |  |
| `token` | `string` | Yes |  |
| `password` | `string` | Yes | max 128 chars |

### AdminDashboardResponse

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `clinicTime` | `string (date-time)` | Yes |  |
| `total` | `integer (int32)` | Yes |  |
| `awaitingArrival` | `integer (int32)` | Yes |  |
| `onlineToday` | `integer (int32)` | Yes |  |
| `onlineWithoutLink` | `integer (int32)` | Yes |  |
| `checkedIn` | `integer (int32)` | Yes |  |
| `completed` | `integer (int32)` | Yes |  |
| `cancelled` | `integer (int32)` | Yes |  |
| `unpaid` | `integer (int32)` | Yes |  |
| `revenueToday` | `number (double)` | Yes |  |
| `activeDoctors` | `integer (int32)` | Yes |  |
| `patients` | `integer (int32)` | Yes |  |
| `today` | array of `object` (`id`, `reference`, `status`, `startAt`, `endAt`, `reason`, `channel`, `doctor`, `patient`, `paymentStatus`, `amountPaid`, `paymentMethod`, `checkedInAt`, `cancelReason`, `hasMedicalRecord`, `canPatientChange`, `consultationType`, `hasMeetingLink`, `joinOpensAt`, `joinClosesAt`) | Yes |  |

### AppointmentDto

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `id` | `integer (int32)` | Yes |  |
| `reference` | `string` | Yes |  |
| `status` | `string` | Yes |  |
| `startAt` | `string (date-time)` | Yes |  |
| `endAt` | `string (date-time)` | Yes |  |
| `reason` | `string` or `null` | Yes |  |
| `channel` | `string` | Yes |  |
| `doctor` | `object` (`id`, `name`, `specialization`, `title`, `fee`) | Yes |  |
| `patient` | `object` (`id`, `name`, `email`, `phone`) | Yes |  |
| `paymentStatus` | `string` | Yes |  |
| `amountPaid` | `number (double)` or `null` | Yes |  |
| `paymentMethod` | `string` or `null` | Yes |  |
| `checkedInAt` | `string (date-time)` or `null` | Yes |  |
| `cancelReason` | `string` or `null` | Yes |  |
| `hasMedicalRecord` | `boolean` | Yes |  |
| `canPatientChange` | `boolean` | Yes |  |
| `consultationType` | `string` | Yes |  |
| `hasMeetingLink` | `boolean` | Yes |  |
| `joinOpensAt` | `string (date-time)` or `null` | Yes |  |
| `joinClosesAt` | `string (date-time)` or `null` | Yes |  |

### BookRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `doctorId` | `integer (int32)` | No | range 1–2147483647 |
| `startAt` | `string (date-time)` | No |  |
| `reason` | `string` or `null` | No | max 500 chars |
| `patientId` | `integer (int32)` or `null` | No |  |
| `consultationType` | `string` or `null` | No | pattern `^(InPerson\|Online)$` |

### CancelRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `reason` | `string` or `null` | No | max 500 chars |

### ChangePasswordRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `currentPassword` | `string` | Yes |  |
| `newPassword` | `string` | Yes | max 128 chars |

### ClinicFeatures

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `onlineConsultation` | `boolean` | Yes |  |
| `onlineJoinOpensMinutesBefore` | `integer (int32)` | Yes |  |
| `onlineJoinClosesMinutesAfterEnd` | `integer (int32)` | Yes |  |

### ConfirmEmailRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `userId` | `string` | Yes |  |
| `token` | `string` | Yes |  |

### DoctorDashboardResponse

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `doctorId` | `integer (int32)` | Yes |  |
| `firstName` | `string` | Yes |  |
| `lastName` | `string` | Yes |  |
| `specialization` | `string` | Yes |  |
| `todayTotal` | `integer (int32)` | Yes |  |
| `waiting` | `integer (int32)` | Yes |  |
| `completed` | `integer (int32)` | Yes |  |
| `upcomingWeek` | `integer (int32)` | Yes |  |
| `onlineToday` | `integer (int32)` | Yes |  |
| `onlineWithoutLink` | `integer (int32)` | Yes |  |
| `unreadNotifications` | `integer (int32)` | Yes |  |
| `today` | array of `object` (`id`, `reference`, `status`, `startAt`, `endAt`, `reason`, `channel`, `doctor`, `patient`, `paymentStatus`, `amountPaid`, `paymentMethod`, `checkedInAt`, `cancelReason`, `hasMedicalRecord`, `canPatientChange`, `consultationType`, `hasMeetingLink`, `joinOpensAt`, `joinClosesAt`) | Yes |  |

### DoctorInvitationCreatedResponse

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `id` | `integer (int32)` | Yes |  |
| `message` | `string` | Yes |  |

### DoctorSummaryDto

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `id` | `integer (int32)` | Yes |  |
| `name` | `string` | Yes |  |
| `initials` | `string` | Yes |  |
| `specializationId` | `integer (int32)` | Yes |  |
| `specialization` | `string` | Yes |  |
| `title` | `string` | Yes |  |
| `qualifications` | `string` | Yes |  |
| `yearsExperience` | `integer (int32)` | Yes |  |
| `consultationFee` | `number (double)` | Yes |  |
| `room` | `string` or `null` | Yes |  |
| `bio` | `string` or `null` | Yes |  |
| `isActive` | `boolean` | Yes |  |
| `nextAvailable` | `string (date-time)` or `null` | Yes |  |
| `availableOnDate` | `boolean` | Yes |  |
| `email` | `string` or `null` | Yes |  |
| `invitationPending` | `boolean` | Yes |  |
| `userId` | `string (uuid)` or `null` | Yes |  |

### DoctorUpsertRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `firstName` | `string` | Yes | max 100 chars |
| `lastName` | `string` | Yes | max 100 chars |
| `email` | `string` or `null` | No | max 256 chars |
| `phone` | `string` or `null` | No | max 20 chars |
| `specializationId` | `integer (int32)` | No | range 1–2147483647 |
| `qualifications` | `string` | Yes | max 200 chars |
| `yearsExperience` | `integer (int32)` | No | range 0–70 |
| `consultationFee` | `number (double)` | No | range 0–1000000 |
| `room` | `string` or `null` | No | max 30 chars |
| `bio` | `string` or `null` | No | max 1000 chars |

### EmailRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `email` | `string` | Yes |  |

### HealthResponse

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `status` | `string` | Yes |  |
| `service` | `string` | Yes |  |
| `clinicTime` | `string (date-time)` | Yes |  |
| `timeZone` | `string` | Yes |  |
| `database` | `object` (`canConnect`, `name`, `compatibilityLevel`, `serverVersion`, `pendingMigrations`) | Yes |  |

### HttpValidationProblemDetails

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `type` | `string` or `null` | No |  |
| `title` | `string` or `null` | No |  |
| `status` | `integer (int32)` or `null` | No |  |
| `detail` | `string` or `null` | No |  |
| `instance` | `string` or `null` | No |  |
| `errors` | `object` | No |  |

### JoinInfo

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `appointmentId` | `integer (int32)` | Yes |  |
| `url` | `string` | Yes |  |
| `provider` | `string` | Yes |  |
| `opensAt` | `string (date-time)` | Yes |  |
| `closesAt` | `string (date-time)` | Yes |  |
| `paymentStatus` | `string` | Yes |  |
| `notice` | `string` | Yes |  |

### LeaveDto

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `id` | `integer (int32)` | Yes |  |
| `startAt` | `string (date-time)` | Yes |  |
| `endAt` | `string (date-time)` | Yes |  |
| `reason` | `string` or `null` | Yes |  |

### LeaveRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `startAt` | `string (date-time)` | No |  |
| `endAt` | `string (date-time)` | No |  |
| `reason` | `string` or `null` | No | max 200 chars |

### LoginRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `email` | `string` | Yes |  |
| `password` | `string` | Yes |  |
| `rememberMe` | `boolean` | No |  |

### MedicalRecordDto

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `id` | `integer (int32)` | Yes |  |
| `appointmentId` | `integer (int32)` | Yes |  |
| `complaint` | `string` or `null` | Yes |  |
| `diagnosis` | `string` or `null` | Yes |  |
| `treatment` | `string` or `null` | Yes |  |
| `prescription` | `string` or `null` | Yes |  |
| `notes` | `string` or `null` | Yes |  |
| `followUpDate` | `string (date)` or `null` | Yes |  |
| `updatedAtUtc` | `string (date-time)` | Yes |  |
| `doctorName` | `string` | Yes |  |
| `appointmentAt` | `string (date-time)` | Yes |  |

### MedicalRecordRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `complaint` | `string` or `null` | No | max 2000 chars |
| `diagnosis` | `string` or `null` | No | max 2000 chars |
| `treatment` | `string` or `null` | No | max 2000 chars |
| `prescription` | `string` or `null` | No | max 2000 chars |
| `notes` | `string` or `null` | No | max 4000 chars |
| `followUpDate` | `string (date)` or `null` | No |  |

### MeetingLinkInfo

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `appointmentId` | `integer (int32)` | Yes |  |
| `hasLink` | `boolean` | Yes |  |
| `host` | `string` or `null` | Yes |  |
| `updatedAt` | `string (date-time)` or `null` | Yes |  |
| `url` | `string` or `null` | Yes |  |

### MeetingLinkRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `url` | `string` | Yes | max 500 chars |

### MeResponse

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `id` | `string (uuid)` | Yes |  |
| `email` | `string` | Yes |  |
| `firstName` | `string` | Yes |  |
| `lastName` | `string` | Yes |  |
| `role` | `string` | Yes |  |

### MessageDto

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `id` | `integer (int64)` | Yes |  |
| `channel` | `string` | Yes |  |
| `recipient` | `string` | Yes |  |
| `subject` | `string` or `null` | Yes |  |
| `body` | `string` | Yes |  |
| `status` | `string` | Yes |  |
| `provider` | `string` | Yes |  |
| `createdAt` | `string (date-time)` | Yes |  |

### MessageResponse

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `message` | `string` | Yes |  |

### NotificationDto

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `id` | `integer (int64)` | Yes |  |
| `type` | `string` | Yes |  |
| `title` | `string` | Yes |  |
| `message` | `string` | Yes |  |
| `appointmentId` | `integer (int32)` or `null` | Yes |  |
| `isRead` | `boolean` | Yes |  |
| `createdAt` | `string (date-time)` | Yes |  |

### PatientDashboardResponse

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `firstName` | `string` | Yes |  |
| `upcoming` | `integer (int32)` | Yes |  |
| `completed` | `integer (int32)` | Yes |  |
| `unreadNotifications` | `integer (int32)` | Yes |  |
| `clinicTime` | `string (date-time)` | Yes |  |
| `nextAppointment` | `object` (`id`, `reference`, `status`, `startAt`, `endAt`, `reason`, `channel`, `doctor`, `patient`, `paymentStatus`, `amountPaid`, `paymentMethod`, `checkedInAt`, `cancelReason`, `hasMedicalRecord`, `canPatientChange`, `consultationType`, `hasMeetingLink`, `joinOpensAt`, `joinClosesAt`) | Yes | **May be `null`** (no upcoming appointment) |

### PatientDto

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `id` | `integer (int32)` | Yes |  |
| `userId` | `string (uuid)` | Yes |  |
| `firstName` | `string` | Yes |  |
| `lastName` | `string` | Yes |  |
| `email` | `string` | Yes |  |
| `phone` | `string` or `null` | Yes |  |
| `dateOfBirth` | `string (date)` or `null` | Yes |  |
| `gender` | `string` or `null` | Yes |  |
| `address` | `string` or `null` | Yes |  |
| `emergencyContact` | `string` or `null` | Yes |  |
| `nic` | `string` or `null` | Yes |  |
| `isActive` | `boolean` | Yes |  |
| `emailConfirmed` | `boolean` | Yes |  |

### PatientUpsertRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `firstName` | `string` | Yes | max 100 chars |
| `lastName` | `string` | Yes | max 100 chars |
| `email` | `string` or `null` | No | max 256 chars |
| `phone` | `string` or `null` | No | max 20 chars |
| `dateOfBirth` | `string (date)` or `null` | No |  |
| `gender` | `string` or `null` | No | max 20 chars |
| `address` | `string` or `null` | No | max 300 chars |
| `emergencyContact` | `string` or `null` | No | max 150 chars |
| `nic` | `string` or `null` | No | pattern `^(\d{9}[VvXx]\|\d{12})$` |

### ProblemDetails

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `type` | `string` or `null` | No |  |
| `title` | `string` or `null` | No |  |
| `status` | `integer (int32)` or `null` | No |  |
| `detail` | `string` or `null` | No |  |
| `instance` | `string` or `null` | No |  |

### RegisterRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `firstName` | `string` | Yes | max 100 chars |
| `lastName` | `string` | Yes | max 100 chars |
| `email` | `string` | Yes | max 256 chars |
| `phone` | `string` or `null` | No | max 20 chars |
| `password` | `string` | Yes | max 128 chars |

### ReportSummaryResponse

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `from` | `string (date-time)` | Yes |  |
| `to` | `string (date-time)` | Yes |  |
| `total` | `integer (int32)` | Yes |  |
| `byStatus` | array of `object` (`status`, `count`) | Yes |  |
| `byDoctor` | array of `object` (`doctorId`, `doctor`, `specialization`, `total`, `completed`, `cancelled`, `noShow`, `revenue`) | Yes |  |
| `patientActivity` | array of `object` (`patientId`, `patient`, `visits`, `booked`, `cancelled`, `noShow`, `lastAppointment`) | Yes |  |
| `payments` | `object` (`currency`, `collected`, `refunded`, `byMethod`, `failedAttempts`, `unpaidAppointments`) | Yes | **May be `null`** (Admin only; `null` for doctors) |
| `byChannel` | array of `object` (`channel`, `count`) | Yes |  |
| `byConsultationType` | array of `object` (`type`, `count`, `completed`) | Yes |  |
| `schedules` | array of `object` (`doctorId`, `doctor`, `day`, `start`, `end`, `slotMinutes`) | Yes |  |

### RescheduleRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `startAt` | `string (date-time)` | No |  |

### ResetPasswordRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `email` | `string` | Yes |  |
| `token` | `string` | Yes |  |
| `newPassword` | `string` | Yes | max 128 chars |

### SessionDto

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `id` | `integer (int32)` | Yes |  |
| `dayOfWeek` | `integer (int32)` | Yes |  |
| `startTime` | `string` | Yes |  |
| `endTime` | `string` | Yes |  |
| `slotMinutes` | `integer (int32)` | Yes |  |

### SessionInput

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `dayOfWeek` | `integer (int32)` | No | range 0–6 |
| `startTime` | `string` | Yes |  |
| `endTime` | `string` | Yes |  |
| `slotMinutes` | `integer (int32)` | No | range 15–60 |

### SimulatedPaymentRequest

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `outcome` | `string` | Yes | pattern `^(success\|fail)$` |

### Slot

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `startAt` | `string (date-time)` | Yes |  |
| `endAt` | `string (date-time)` | Yes |  |
| `available` | `boolean` | Yes |  |

### SpecializationDto

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `id` | `integer (int32)` | Yes |  |
| `name` | `string` | Yes |  |
| `practitionerTitle` | `string` | Yes |  |
| `iconKey` | `string` | Yes |  |

### UnreadCountResponse

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `count` | `integer (int32)` | Yes |  |

### UserStatusResponse

| JSON property | Type | Required | Constraints |
|---|---|---|---|
| `userId` | `string (uuid)` | Yes |  |
| `isActive` | `boolean` | Yes |  |


---

## I. Verification status, exclusions and limitations

### I.1 Verification (10 December 2026)
| Check | Result | Done by |
|---|---|---|
| `dotnet build backend/Medora.slnx` | Succeeded, 0 errors. 6 warnings, all **NU1902** NuGet advisories for `Microsoft.AspNetCore.Identity.EntityFrameworkCore` / `Microsoft.Extensions.Identity.Core` 10.0.15 (GHSA-47j5-f64q-w7xc). They are not caused by the Swagger change, and the packages were not upgraded (out of scope) | Claude Code |
| New OpenAPI tests (`OpenApiTests.cs`, no database) | **9 / 9 passed**: document valid; all 62 registered `/api` endpoints documented exactly once, no extra or duplicate routes; every operation has a summary, a module tag and a success response; security requirements match the endpoint metadata; Swagger UI served with the XSRF interceptor in Development; anonymous `401` and missing-antiforgery `400` still enforced; UI and document **not** exposed in Production | Claude Code |
| Full backend suite (75 existing + 9 new = **84** expected) | **Pending**: must be run by the team in VS Code (it needs LocalDB) | Team |
| Swagger UI opens in a real browser (https://localhost:7149/swagger) | **Confirmed** by R. Savithkumar on 10 Dec 2026, after trusting the local HTTPS development certificate on that PC | User |
| Interactive calls through Swagger UI: sign-in as Patient, Doctor and Admin, role and ownership checks | **Pending**: not yet recorded | Team |

### I.2 Intentional exclusions
- `GET /api/dev/mailbox` is excluded from OpenAPI (`ExcludeFromDescription`) because:
  - it is a development tool, not part of the application contract;
  - it exists only when `DevMailbox:Enabled` is true;
  - it returns working one-time links.

  It is documented in C.21.
- **Infrastructure routes are not application endpoints:** `GET /openapi/v1.json` (the document itself) and the Swagger UI
  static files under `/swagger`.

### I.3 Schema limitations
- Response bodies that the code builds as anonymous objects are described by **documentation-only records** in
  `backend/Medora.Api/Infrastructure/OpenApi/OpenApiDocTypes.cs`:
  - `{ message }` responses;
  - the dashboards;
  - the report summary;
  - unread count, user status and invitation-created responses.

  They mirror the current JSON exactly but are not used at runtime. **If a handler's anonymous object changes, update the
  matching record.**
- String fields with fixed values (`status`, `paymentStatus`, `channel`, `consultationType`, notification `type`) are
  plain strings in the schema. Their values are listed in section D.
- `[EmailAddress]` and `[Phone]` checks are enforced on the server but are not shown as schema formats. Nested objects that
  can be `null` (`ReportSummaryResponse.payments`, `PatientDashboardResponse.nextAppointment`) are not marked as nullable by
  the generator; section H notes them.
- OpenAPI contains request examples. Response examples are in this document (section C), not in OpenAPI.
- `401` and `403` from the authentication layer have no title specific to the endpoint.
