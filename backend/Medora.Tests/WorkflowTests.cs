using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Medora.Api.Data;
using Medora.Api.Domain;
using Medora.Api.Features.Operations;
using Medora.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Medora.Tests;

/// <summary>End-to-end clinic workflow through the real API and SQL Server (definition of done items 1–9).</summary>
[Collection(DatabaseCollection.Name)]
public class WorkflowTests(MedoraApiFactory factory)
{
    private static readonly TimeSpan Colombo = TimeSpan.FromHours(5.5);

    private static async Task<HttpClient> SignedIn(MedoraApiFactory f, AppUser u)
    {
        var c = await f.CreateApiClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await c.LoginAsync(u.Email!, TestData.Password)).StatusCode);
        return c;
    }

    /// <summary>First free slot at least <paramref name="minutesFromNow"/> minutes ahead (today if possible).</summary>
    private static async Task<DateTimeOffset> FreeSlot(HttpClient c, int doctorId, int minutesFromNow = 20, int dayOffset = 0)
    {
        var now = DateTimeOffset.UtcNow.ToOffset(Colombo);
        for (var d = dayOffset; d < dayOffset + 3; d++)
        {
            var date = DateOnly.FromDateTime(now.Date).AddDays(d);
            var slots = await c.GetFromJsonAsync<JsonElement>($"/api/doctors/{doctorId}/slots?date={date:yyyy-MM-dd}");
            foreach (var s in slots.EnumerateArray())
            {
                var start = s.GetProperty("startAt").GetDateTimeOffset();
                if (s.GetProperty("available").GetBoolean() && start > now.AddMinutes(minutesFromNow)) return start;
            }
        }
        throw new InvalidOperationException("No free slot found.");
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Complete_patient_admin_doctor_workflow()
    {
        await using var data = new TestData(factory);
        var (patientUser, _) = await data.CreateAccountAsync(Roles.Patient);
        var (otherPatientUser, _) = await data.CreateAccountAsync(Roles.Patient);
        var (adminUser, _) = await data.CreateAccountAsync(Roles.Admin);
        var (doctorUser, doctorId) = await data.CreateAccountAsync(Roles.Doctor, withAllDaySessions: true);

        var patient = await SignedIn(factory, patientUser);
        var other = await SignedIn(factory, otherPatientUser);
        var admin = await SignedIn(factory, adminUser);
        var doctor = await SignedIn(factory, doctorUser);

        // 2. Patient finds the doctor and books an available slot today.
        var found = await patient.GetFromJsonAsync<JsonElement>("/api/doctors?q=Test");
        Assert.Contains(found.EnumerateArray(), d => d.GetProperty("id").GetInt32() == doctorId);
        var start = await FreeSlot(patient, doctorId);
        var book = await patient.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = start, reason = "Headache" });
        Assert.Equal(HttpStatusCode.Created, book.StatusCode);
        var appt = await Json(book);
        var id = appt.GetProperty("id").GetInt32();
        Assert.Equal("Confirmed", appt.GetProperty("status").GetString());
        Assert.Equal("Pending", appt.GetProperty("paymentStatus").GetString());

        // 3. A conflicting booking for the same slot is rejected; the slot shows as unavailable.
        var clash = await other.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = start });
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);
        var slots = await other.GetFromJsonAsync<JsonElement>($"/api/doctors/{doctorId}/slots?date={start:yyyy-MM-dd}");
        Assert.False(slots.EnumerateArray().First(s => s.GetProperty("startAt").GetDateTimeOffset() == start).GetProperty("available").GetBoolean());

        // 8. The other patient cannot see this appointment.
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/appointments/{id}")).StatusCode);

        // 4. Admin sees it, records a cash payment (once), and checks the patient in.
        var todayList = await admin.GetFromJsonAsync<JsonElement>($"/api/appointments?date={start:yyyy-MM-dd}&doctorId={doctorId}");
        Assert.Contains(todayList.EnumerateArray(), a => a.GetProperty("id").GetInt32() == id);
        var pay = await admin.PostAsync($"/api/appointments/{id}/payments/cash", null);
        Assert.Equal("Paid", (await Json(pay)).GetProperty("paymentStatus").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/appointments/{id}/payments/cash", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await patient.PostAsJsonAsync($"/api/appointments/{id}/payments/simulated", new { outcome = "success" })).StatusCode);
        var checkIn = await admin.PostAsync($"/api/appointments/{id}/check-in", null);
        Assert.Equal("CheckedIn", (await Json(checkIn)).GetProperty("status").GetString());

        // 5. Doctor sees it, cannot complete without notes, records notes, completes.
        var dash = await doctor.GetFromJsonAsync<JsonElement>("/api/dashboard/doctor");
        Assert.Contains(dash.GetProperty("today").EnumerateArray(), a => a.GetProperty("id").GetInt32() == id);
        Assert.Equal(HttpStatusCode.Conflict, (await doctor.PostAsync($"/api/appointments/{id}/complete", null)).StatusCode);
        var notes = await doctor.PutAsJsonAsync($"/api/appointments/{id}/medical-record", new
        {
            complaint = "Headache for 3 days", diagnosis = "Tension-type headache (fictional)", treatment = "Rest and hydration", prescription = "Paracetamol 500 mg",
            notes = "Doctor-only private note"
        });
        Assert.Equal(HttpStatusCode.OK, notes.StatusCode);
        Assert.Equal("Completed", (await Json(await doctor.PostAsync($"/api/appointments/{id}/complete", null))).GetProperty("status").GetString());

        // 8. Admins can never read medical notes; the patient can read their own.
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync($"/api/appointments/{id}/medical-record")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/appointments/{id}/medical-record")).StatusCode);
        var own = await patient.GetFromJsonAsync<JsonElement>($"/api/appointments/{id}/medical-record");
        Assert.Equal("Tension-type headache (fictional)", own.GetProperty("diagnosis").GetString());
        Assert.Equal(JsonValueKind.Null, own.GetProperty("notes").ValueKind); // private notes never reach the patient
        var doctorView = await doctor.GetFromJsonAsync<JsonElement>($"/api/appointments/{id}/medical-record");
        Assert.Equal("Doctor-only private note", doctorView.GetProperty("notes").GetString());

        // 6. Patient sees the updated status and notifications.
        var mine = await patient.GetFromJsonAsync<JsonElement>($"/api/appointments/{id}");
        Assert.Equal("Completed", mine.GetProperty("status").GetString());
        var notifications = await patient.GetFromJsonAsync<JsonElement>("/api/notifications");
        var titles = notifications.EnumerateArray().Select(n => n.GetProperty("title").GetString()).ToList();
        Assert.Contains("Appointment confirmed", titles);
        Assert.Contains("Payment received", titles);
        Assert.Contains("Consultation completed", titles);

        // 7. Authorized staff see reports; patients cannot.
        var report = await admin.GetFromJsonAsync<JsonElement>($"/api/reports/summary?from={start:yyyy-MM-dd}&to={start:yyyy-MM-dd}");
        Assert.True(report.GetProperty("total").GetInt32() >= 1);
        Assert.True(report.GetProperty("payments").GetProperty("collected").GetDecimal() >= 2000m);
        var doctorReport = await doctor.GetFromJsonAsync<JsonElement>($"/api/reports/summary?from={start:yyyy-MM-dd}&to={start:yyyy-MM-dd}");
        Assert.Equal(JsonValueKind.Null, doctorReport.GetProperty("payments").ValueKind); // payments are Admin-only
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.GetAsync("/api/reports/summary")).StatusCode);

        // Medical record reads/writes were audited.
        await using var db = factory.CreateDbContext();
        Assert.True(await db.AuditLogs.AnyAsync(l => l.UserId == doctorUser.Id && l.Action == "MedicalRecord.Write"));
    }

    [Fact]
    public async Task Patient_cancel_and_reschedule_respect_the_cutoff_and_free_the_slot()
    {
        await using var data = new TestData(factory);
        var (patientUser, _) = await data.CreateAccountAsync(Roles.Patient);
        var (adminUser, _) = await data.CreateAccountAsync(Roles.Admin);
        var (_, doctorId) = await data.CreateAccountAsync(Roles.Doctor, withAllDaySessions: true);
        var patient = await SignedIn(factory, patientUser);
        var admin = await SignedIn(factory, adminUser);

        // A slot two days ahead can be rescheduled and cancelled online.
        var first = await FreeSlot(patient, doctorId, dayOffset: 2);
        var id = (await Json(await patient.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = first }))).GetProperty("id").GetInt32();
        var later = first.AddHours(2);
        var moved = await patient.PostAsJsonAsync($"/api/appointments/{id}/reschedule", new { startAt = later });
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        // The original slot is free again.
        var slots = await patient.GetFromJsonAsync<JsonElement>($"/api/doctors/{doctorId}/slots?date={first:yyyy-MM-dd}");
        Assert.True(slots.EnumerateArray().First(s => s.GetProperty("startAt").GetDateTimeOffset() == first).GetProperty("available").GetBoolean());
        // Simulated online payment, then cancellation → simulated refund.
        Assert.Equal(HttpStatusCode.PaymentRequired, (await patient.PostAsJsonAsync($"/api/appointments/{id}/payments/simulated", new { outcome = "fail" })).StatusCode);
        Assert.Equal("Paid", (await Json(await patient.PostAsJsonAsync($"/api/appointments/{id}/payments/simulated", new { outcome = "success" }))).GetProperty("paymentStatus").GetString());
        var cancelled = await Json(await patient.PostAsJsonAsync($"/api/appointments/{id}/cancel", new { reason = "Travelling" }));
        Assert.Equal("Cancelled", cancelled.GetProperty("status").GetString());
        Assert.Equal("Refunded", cancelled.GetProperty("paymentStatus").GetString());

        // Within the 2-hour cut-off the patient must contact the clinic; admin can still cancel.
        var soon = await FreeSlot(patient, doctorId, minutesFromNow: 20);
        if ((soon - DateTimeOffset.UtcNow).TotalHours < 2)
        {
            var soonId = (await Json(await patient.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = soon }))).GetProperty("id").GetInt32();
            Assert.Equal(HttpStatusCode.Conflict, (await patient.PostAsJsonAsync($"/api/appointments/{soonId}/cancel", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/appointments/{soonId}/cancel", new { reason = "Doctor unavailable" })).StatusCode);
        }
    }

    [Fact]
    public async Task Admin_books_for_a_walk_in_patient_and_role_boundaries_hold()
    {
        await using var data = new TestData(factory);
        var (adminUser, _) = await data.CreateAccountAsync(Roles.Admin);
        var (patientUser, unrelatedPatientId) = await data.CreateAccountAsync(Roles.Patient);
        var (doctorUser, doctorId) = await data.CreateAccountAsync(Roles.Doctor, withAllDaySessions: true);
        var (_, otherDoctorId) = await data.CreateAccountAsync(Roles.Doctor);
        var admin = await SignedIn(factory, adminUser);
        var patient = await SignedIn(factory, patientUser);
        var doctor = await SignedIn(factory, doctorUser);

        var email = TestData.NewEmail("walkin"); data.TrackEmail(email);
        var created = await admin.PostAsJsonAsync("/api/patients", new { firstName = "Walk", lastName = "In", email, phone = "+94771112223", nic = "199012345678" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var walkInId = (await Json(created)).GetProperty("id").GetInt32();
        var start = await FreeSlot(admin, doctorId, dayOffset: 1);
        var booked = await admin.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = start, patientId = walkInId });
        Assert.Equal(HttpStatusCode.Created, booked.StatusCode);
        Assert.Equal("Reception", (await Json(booked)).GetProperty("channel").GetString()); // stored channel value kept after the Admin rename (D15)

        // NIC is encrypted at rest.
        await using (var db = factory.CreateDbContext())
        {
            var raw = await db.Database.SqlQuery<string>($"SELECT Nic AS [Value] FROM Patients WHERE Id = {walkInId}").SingleAsync();
            Assert.NotEqual("199012345678", raw);
        }

        // Role boundaries (server-side).
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.GetAsync("/api/patients")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.GetAsync("/api/messages")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.PostAsync($"/api/appointments/{1}/check-in", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = start })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.PutAsJsonAsync($"/api/doctors/{otherDoctorId}/sessions", Array.Empty<object>())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await doctor.GetAsync($"/api/patients/{walkInId}/history")).StatusCode);         // their patient
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.GetAsync($"/api/patients/{unrelatedPatientId}/history")).StatusCode); // not their patient
        Assert.Equal(HttpStatusCode.Forbidden, (await doctor.GetAsync($"/api/patients/{unrelatedPatientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await (await factory.CreateApiClientAsync()).GetAsync("/api/appointments")).StatusCode);
    }

    [Fact]
    public async Task Doctor_manages_own_schedule_and_leave_with_overlap_protection()
    {
        await using var data = new TestData(factory);
        var (doctorUser, doctorId) = await data.CreateAccountAsync(Roles.Doctor);
        var doctor = await SignedIn(factory, doctorUser);

        var ok = await doctor.PutAsJsonAsync($"/api/doctors/{doctorId}/sessions", new[]
        {
            new { dayOfWeek = 1, startTime = "09:00", endTime = "12:00", slotMinutes = 30 },
            new { dayOfWeek = 1, startTime = "14:00", endTime = "16:00", slotMinutes = 30 },
        });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var overlap = await doctor.PutAsJsonAsync($"/api/doctors/{doctorId}/sessions", new[]
        {
            new { dayOfWeek = 2, startTime = "09:00", endTime = "12:00", slotMinutes = 30 },
            new { dayOfWeek = 2, startTime = "11:00", endTime = "13:00", slotMinutes = 30 },
        });
        Assert.Equal(HttpStatusCode.BadRequest, overlap.StatusCode);

        var leaveStart = new DateTimeOffset(DateTime.Today.AddDays(30), Colombo);
        Assert.Equal(HttpStatusCode.OK, (await doctor.PostAsJsonAsync($"/api/doctors/{doctorId}/leaves", new { startAt = leaveStart, endAt = leaveStart.AddDays(1), reason = "Conference" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await doctor.PostAsJsonAsync($"/api/doctors/{doctorId}/leaves", new { startAt = leaveStart.AddHours(12), endAt = leaveStart.AddDays(2) })).StatusCode);
    }

    [Fact]
    public async Task Reminder_service_sends_each_reminder_once()
    {
        await using var data = new TestData(factory);
        var (patientUser, _) = await data.CreateAccountAsync(Roles.Patient);
        var (_, doctorId) = await data.CreateAccountAsync(Roles.Doctor, withAllDaySessions: true);
        var patient = await SignedIn(factory, patientUser);
        var start = await FreeSlot(patient, doctorId, minutesFromNow: 30);
        if ((start - DateTimeOffset.UtcNow).TotalHours > 24) return; // late-night edge case: nothing within the window
        var id = (await Json(await patient.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = start }))).GetProperty("id").GetInt32();

        var reminders = factory.Services.GetRequiredService<ReminderService>();
        await reminders.RunOnceAsync();
        await reminders.RunOnceAsync(); // idempotent

        await using var db = factory.CreateDbContext();
        var keys = await db.OutboundMessages.Where(m => m.AppointmentId == id && m.ReminderKey != null).Select(m => m.ReminderKey!).ToListAsync();
        Assert.NotEmpty(keys);
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.All(keys, k => Assert.Equal(1, keys.Count(x => x == k)));
    }

    [Fact]
    public async Task Two_doctors_sharing_a_patient_never_see_each_others_private_notes()
    {
        await using var data = new TestData(factory);
        var (patientUser, patientId) = await data.CreateAccountAsync(Roles.Patient);
        var (doctorAUser, doctorAId) = await data.CreateAccountAsync(Roles.Doctor);
        var (doctorBUser, doctorBId) = await data.CreateAccountAsync(Roles.Doctor);
        var (unrelatedUser, _) = await data.CreateAccountAsync(Roles.Doctor);
        var (adminUser, _) = await data.CreateAccountAsync(Roles.Admin);

        // Two completed visits of the same patient, one with each doctor, each with a private note (fictional text).
        const string noteA = "Private note of doctor A (fictional)", noteB = "Private note of doctor B (fictional)";
        int apptA, apptB;
        await using (var db = factory.CreateDbContext())
        {
            // Past dates (notes cannot be saved for future visits); fresh doctors and patient, so no slot clash with other data.
            var today = DateTime.SpecifyKind(DateTimeOffset.UtcNow.ToOffset(Colombo).Date, DateTimeKind.Unspecified);
            var a = TestData.NewAppointment(doctorAId, patientId, new DateTimeOffset(today.AddDays(-2).AddHours(10), Colombo)); a.Status = AppointmentStatus.Completed;
            var b = TestData.NewAppointment(doctorBId, patientId, new DateTimeOffset(today.AddDays(-1).AddHours(11), Colombo)); b.Status = AppointmentStatus.Completed;
            db.Appointments.AddRange(a, b);
            await db.SaveChangesAsync();
            db.MedicalRecords.AddRange(
                new MedicalRecord { AppointmentId = a.Id, PatientId = patientId, DoctorId = doctorAId, Diagnosis = "Diagnosis A (fictional)", Notes = noteA },
                new MedicalRecord { AppointmentId = b.Id, PatientId = patientId, DoctorId = doctorBId, Diagnosis = "Diagnosis B (fictional)", Notes = noteB });
            await db.SaveChangesAsync();
            (apptA, apptB) = (a.Id, b.Id);
        }

        var doctorA = await SignedIn(factory, doctorAUser);
        var doctorB = await SignedIn(factory, doctorBUser);
        var patient = await SignedIn(factory, patientUser);
        var admin = await SignedIn(factory, adminUser);
        var unrelated = await SignedIn(factory, unrelatedUser);

        // Each doctor sees the shared clinical summary of both visits, but only their own private note.
        foreach (var (client, own, ownNote, otherNote) in new[] { (doctorA, apptA, noteA, noteB), (doctorB, apptB, noteB, noteA) })
        {
            var res = await client.GetAsync($"/api/patients/{patientId}/history");
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            var raw = await res.Content.ReadAsStringAsync();
            Assert.DoesNotContain(otherNote, raw); // never in the response at all
            var history = JsonDocument.Parse(raw).RootElement.EnumerateArray().ToList();
            Assert.Equal(2, history.Count);
            Assert.All(history, h => Assert.False(string.IsNullOrEmpty(h.GetProperty("diagnosis").GetString())));
            Assert.Equal(ownNote, history.Single(h => h.GetProperty("appointmentId").GetInt32() == own).GetProperty("notes").GetString());
            Assert.Equal(JsonValueKind.Null, history.Single(h => h.GetProperty("appointmentId").GetInt32() != own).GetProperty("notes").ValueKind);
        }

        // A doctor still reads (and keeps) the full record of their own consultation, but not another doctor's.
        Assert.Equal(noteA, (await doctorA.GetFromJsonAsync<JsonElement>($"/api/appointments/{apptA}/medical-record")).GetProperty("notes").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await doctorA.GetAsync($"/api/appointments/{apptB}/medical-record")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await doctorB.GetAsync($"/api/appointments/{apptA}/medical-record")).StatusCode);

        // The patient sees both clinical summaries, never a private note.
        foreach (var id in new[] { apptA, apptB })
        {
            var raw = await (await patient.GetAsync($"/api/appointments/{id}/medical-record")).Content.ReadAsStringAsync();
            Assert.Contains("Diagnosis", raw);
            Assert.DoesNotContain(noteA, raw);
            Assert.DoesNotContain(noteB, raw);
        }

        // Admins and unrelated doctors get nothing.
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync($"/api/patients/{patientId}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync($"/api/appointments/{apptA}/medical-record")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await unrelated.GetAsync($"/api/patients/{patientId}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await unrelated.GetAsync($"/api/appointments/{apptA}/medical-record")).StatusCode);

        // Doctor A editing their own record later does not expose or overwrite doctor B's note.
        var save = await doctorA.PutAsJsonAsync($"/api/appointments/{apptA}/medical-record", new { diagnosis = "Diagnosis A updated (fictional)", notes = noteA });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        Assert.DoesNotContain(noteB, await save.Content.ReadAsStringAsync());
        await using (var db = factory.CreateDbContext())
            Assert.Equal(noteB, (await db.MedicalRecords.AsNoTracking().SingleAsync(m => m.AppointmentId == apptB)).Notes);
    }

    [Fact]
    public async Task Demo_seeder_is_idempotent()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MedoraDbContext>();
        await MedoraApiFactory.AssertTestDatabaseAsync(db);
        var seeder = scope.ServiceProvider.GetRequiredService<DemoDataSeeder>();
        await using var data = new TestData(factory);
        try
        {
            await seeder.SeedAsync("Seed-Test-Pass-1", includeAppointments: true);
            var counts = await Counts(db);
            await seeder.SeedAsync("Seed-Test-Pass-1", includeAppointments: true);
            Assert.Equal(counts, await Counts(db));
        }
        finally
        {
            foreach (var e in await db.Users.Where(u => u.Email!.EndsWith("@" + DemoDataSeeder.Domain)).Select(u => u.Email!).ToListAsync()) data.TrackEmail(e);
        }

        static async Task<(int, int, int, int)> Counts(MedoraDbContext db) => (
            await db.Users.CountAsync(u => u.Email!.EndsWith("@" + DemoDataSeeder.Domain)),
            await db.Doctors.CountAsync(d => d.User.Email!.EndsWith("@" + DemoDataSeeder.Domain)),
            await db.DoctorSessions.CountAsync(s => s.Doctor.User.Email!.EndsWith("@" + DemoDataSeeder.Domain)),
            await db.Appointments.CountAsync(a => a.Doctor.User.Email!.EndsWith("@" + DemoDataSeeder.Domain)));
    }
}
