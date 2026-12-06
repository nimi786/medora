using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Medora.Api.Domain;
using Medora.Api.Features.Appointments;
using Medora.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace Medora.Tests;

/// <summary>Phase 4 (decision D17): online consultation through external Zoom meeting links — backend and database.</summary>
[Collection(DatabaseCollection.Name)]
public class OnlineConsultationTests(MedoraApiFactory factory)
{
    private static readonly TimeSpan Colombo = TimeSpan.FromHours(5.5);
    // FICTIONAL test-only link (MedoraTest only). The meeting number is the secret part checked for leaks below.
    private const string MeetingNumber = "85012345678";
    private const string Link = "https://us05web.zoom.us/j/" + MeetingNumber + "?pwd=FictionalTestOnly1";

    private static async Task<HttpClient> SignedIn(WebApplicationFactory<Program> f, AppUser u)
    {
        var c = await MedoraApiFactory.CreateApiClientAsync(f);
        Assert.Equal(HttpStatusCode.OK, (await c.LoginAsync(u.Email!, TestData.Password)).StatusCode);
        return c;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) => JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    private static async Task<DateTimeOffset> FreeSlot(HttpClient c, int doctorId, int minutesFromNow = 20)
    {
        var now = DateTimeOffset.UtcNow.ToOffset(Colombo);
        for (var d = 0; d < 3; d++)
        {
            var date = DateOnly.FromDateTime(now.Date).AddDays(d);
            foreach (var s in (await c.GetFromJsonAsync<JsonElement>($"/api/doctors/{doctorId}/slots?date={date:yyyy-MM-dd}")).EnumerateArray())
                if (s.GetProperty("available").GetBoolean() && s.GetProperty("startAt").GetDateTimeOffset() > now.AddMinutes(minutesFromNow))
                    return s.GetProperty("startAt").GetDateTimeOffset();
        }
        throw new InvalidOperationException("No free slot found.");
    }

    /// <summary>The current 15-minute grid slot in clinic time, so the join window is open now.</summary>
    private static DateTimeOffset CurrentGridSlot()
    {
        var now = DateTimeOffset.UtcNow.ToOffset(Colombo);
        return new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute - now.Minute % 15, 0, Colombo);
    }

    /// <summary>Inserts an online appointment directly (bypassing the "not in the past" booking rule).</summary>
    private async Task<int> InsertAppointmentAsync(int doctorId, int patientId, DateTimeOffset start, ConsultationType type = ConsultationType.Online)
    {
        await using var db = factory.CreateDbContext();
        await MedoraApiFactory.AssertTestDatabaseAsync(db);
        var a = TestData.NewAppointment(doctorId, patientId, start);
        a.ConsultationType = type;
        db.Appointments.Add(a);
        await db.SaveChangesAsync();
        return a.Id;
    }

    [Fact]
    public async Task Migration_keeps_existing_appointments_in_person_and_the_model_matches_the_database()
    {
        await using var db = factory.CreateDbContext();
        Assert.False(db.Database.HasPendingModelChanges()); // hand-written migration + snapshot match the model
        var applied = await db.Database.GetAppliedMigrationsAsync();
        Assert.Contains(applied, m => m.EndsWith("_AddOnlineConsultation"));
        // Existing rows got their value from the column default, so every pre-existing appointment is InPerson.
        var definition = await db.Database.SqlQuery<string>($"""
            SELECT dc.definition AS [Value] FROM sys.default_constraints dc
            JOIN sys.columns c ON c.object_id = dc.parent_object_id AND c.column_id = dc.parent_column_id
            WHERE dc.parent_object_id = OBJECT_ID('dbo.Appointments') AND c.name = 'ConsultationType'
            """).SingleAsync();
        Assert.Contains("InPerson", definition);
        Assert.Equal(0, await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM Appointments WHERE ConsultationType NOT IN ('InPerson','Online')").SingleAsync());
    }

    [Fact]
    public async Task Patient_books_online_or_in_person_and_double_booking_protection_covers_both()
    {
        await using var data = new TestData(factory);
        var (p1, _) = await data.CreateAccountAsync(Roles.Patient);
        var (p2, _) = await data.CreateAccountAsync(Roles.Patient);
        var (_, doctorId) = await data.CreateAccountAsync(Roles.Doctor, withAllDaySessions: true);
        var a = await SignedIn(factory, p1);
        var b = await SignedIn(factory, p2);

        var start = await FreeSlot(a, doctorId);
        var online = await a.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = start, consultationType = "Online" });
        Assert.Equal(HttpStatusCode.Created, online.StatusCode);
        var dto = await Json(online);
        Assert.Equal("Online", dto.GetProperty("consultationType").GetString());
        Assert.False(dto.GetProperty("hasMeetingLink").GetBoolean());
        Assert.Equal(start.AddMinutes(-15), dto.GetProperty("joinOpensAt").GetDateTimeOffset());
        Assert.Equal("Pending", dto.GetProperty("paymentStatus").GetString());

        // The same slot cannot be taken again, whatever the consultation type.
        Assert.Equal(HttpStatusCode.Conflict, (await b.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = start })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await b.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = start, consultationType = "Online" })).StatusCode);

        // Omitting the type keeps today's behaviour: an in-person appointment with no join window.
        var next = await FreeSlot(b, doctorId, 60);
        var inPerson = await Json(await b.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = next }));
        Assert.Equal("InPerson", inPerson.GetProperty("consultationType").GetString());
        Assert.Equal(JsonValueKind.Null, inPerson.GetProperty("joinOpensAt").ValueKind);

        Assert.Equal(HttpStatusCode.BadRequest, (await b.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = next, consultationType = "Video" })).StatusCode);
    }

    [Fact]
    public async Task Online_booking_can_be_switched_off_without_affecting_in_person_booking()
    {
        using var off = factory.WithWebHostBuilder(b => b.UseSetting("Clinic:OnlineConsultationEnabled", "false"));
        await using var data = new TestData(factory);
        var (patient, _) = await data.CreateAccountAsync(Roles.Patient);
        var (_, doctorId) = await data.CreateAccountAsync(Roles.Doctor, withAllDaySessions: true);
        var client = await SignedIn(off, patient);
        var start = await FreeSlot(client, doctorId);
        var refused = await client.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = start, consultationType = "Online" });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("online_unavailable", (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = start })).StatusCode);
    }

    [Fact]
    public async Task Public_clinic_features_report_the_online_switch_without_sign_in()
    {
        var on = await factory.CreateClient().GetFromJsonAsync<JsonElement>("/api/clinic/features");
        Assert.True(on.GetProperty("onlineConsultation").GetBoolean());
        Assert.Equal(15, on.GetProperty("onlineJoinOpensMinutesBefore").GetInt32());

        using var off = factory.WithWebHostBuilder(b => b.UseSetting("Clinic:OnlineConsultationEnabled", "false"));
        var offBody = await off.CreateClient().GetFromJsonAsync<JsonElement>("/api/clinic/features");
        Assert.False(offBody.GetProperty("onlineConsultation").GetBoolean());
    }

    [Theory]
    [InlineData("http://zoom.us/j/1234567890")]                       // not HTTPS
    [InlineData("https://zoom.us.evil.example/j/1234567890")]         // look-alike host
    [InlineData("https://evilzoom.us/j/1234567890")]                  // not a subdomain of zoom.us
    [InlineData("https://meet.google.com/abc-defg-hij")]              // not an approved host
    [InlineData("https://user:pass@zoom.us/j/1234567890")]            // credentials in the URL
    [InlineData("https://zoom.us:8443/j/1234567890")]                 // non-default port
    [InlineData("https://zoom.us/j/1234567890#frag")]                 // fragment
    [InlineData("https://zoom.us/signin")]                            // not a meeting path
    [InlineData("https://zoom.us/j/123")]                             // meeting number too short
    [InlineData("https://zoom.us/j/1234567890?pwd=<script>")]         // unsafe query characters
    [InlineData("https://zoom.us/j/1234567890?pwd=a\"b")]
    [InlineData("https://xn--zom-0na.us/j/1234567890")]               // punycode look-alike, not zoom.us
    [InlineData("javascript:alert(1)")]
    [InlineData("https://203.0.113.5/j/1234567890")]                  // IP address
    [InlineData("zoom.us/j/1234567890")]                              // not absolute
    [InlineData("")]
    public void Meeting_link_validation_rejects_unsafe_or_non_zoom_links(string url) =>
        Assert.Null(MeetingLinkValidator.Normalize(url, ["zoom.us"], out _));

    [Theory]
    [InlineData("https://zoom.us/j/1234567890")]
    [InlineData("https://us05web.zoom.us/j/85012345678?pwd=AbC.12-x")]
    [InlineData("  https://ZOOM.US/my/dr.fernando  ")]
    [InlineData("https://us02web.zoom.us/w/12345678901")]
    public void Meeting_link_validation_accepts_https_zoom_join_links(string url) =>
        Assert.NotNull(MeetingLinkValidator.Normalize(url, ["zoom.us"], out _));

    [Fact]
    public async Task Only_the_assigned_doctor_or_an_admin_can_manage_the_link_and_admins_cannot_read_it()
    {
        await using var data = new TestData(factory);
        var (patientUser, patientId) = await data.CreateAccountAsync(Roles.Patient);
        var (doctorUser, doctorId) = await data.CreateAccountAsync(Roles.Doctor);
        var (otherDoctorUser, _) = await data.CreateAccountAsync(Roles.Doctor);
        var (adminUser, _) = await data.CreateAccountAsync(Roles.Admin);
        var id = await InsertAppointmentAsync(doctorId, patientId, TestData.At(20, 10));
        var inPersonId = await InsertAppointmentAsync(doctorId, patientId, TestData.At(21, 10), ConsultationType.InPerson);

        var patient = await SignedIn(factory, patientUser);
        var doctor = await SignedIn(factory, doctorUser);
        var otherDoctor = await SignedIn(factory, otherDoctorUser);
        var admin = await SignedIn(factory, adminUser);
        var anonymous = await factory.CreateApiClientAsync();
        var body = new { url = Link };

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync($"/api/appointments/{id}/meeting-link", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.PutAsJsonAsync($"/api/appointments/{id}/meeting-link", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherDoctor.PutAsJsonAsync($"/api/appointments/{id}/meeting-link", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await doctor.PutAsJsonAsync($"/api/appointments/{inPersonId}/meeting-link", body)).StatusCode);
        var bad = await doctor.PutAsJsonAsync($"/api/appointments/{id}/meeting-link", new { url = "http://zoom.us/j/1234567890" });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.DoesNotContain("1234567890", await bad.Content.ReadAsStringAsync()); // errors never echo the link

        var set = await admin.PutAsJsonAsync($"/api/appointments/{id}/meeting-link", body);
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        var adminView = await Json(set);
        Assert.True(adminView.GetProperty("hasLink").GetBoolean());
        Assert.Equal("us05web.zoom.us", adminView.GetProperty("host").GetString());
        Assert.Equal(JsonValueKind.Null, adminView.GetProperty("url").ValueKind);                  // Admin manages, cannot read back
        Assert.Equal(JsonValueKind.Null, (await admin.GetFromJsonAsync<JsonElement>($"/api/appointments/{id}/meeting-link")).GetProperty("url").ValueKind);

        var doctorView = await doctor.GetFromJsonAsync<JsonElement>($"/api/appointments/{id}/meeting-link");
        Assert.Equal(Link, doctorView.GetProperty("url").GetString());                              // the assigned doctor can edit it
        Assert.Equal(HttpStatusCode.Forbidden, (await patient.GetAsync($"/api/appointments/{id}/meeting-link")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherDoctor.GetAsync($"/api/appointments/{id}/meeting-link")).StatusCode);
        Assert.True((await patient.GetFromJsonAsync<JsonElement>($"/api/appointments/{id}")).GetProperty("hasMeetingLink").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await doctor.DeleteAsync($"/api/appointments/{id}/meeting-link")).StatusCode);
        Assert.False((await patient.GetFromJsonAsync<JsonElement>($"/api/appointments/{id}")).GetProperty("hasMeetingLink").GetBoolean());

        await using var db = factory.CreateDbContext();
        Assert.True(await db.AuditLogs.AnyAsync(l => l.UserId == adminUser.Id && l.Action == "MeetingLink.Set" && l.EntityId == id.ToString()));
        Assert.True(await db.AuditLogs.AnyAsync(l => l.UserId == doctorUser.Id && l.Action == "MeetingLink.Remove"));
    }

    [Fact]
    public async Task Meeting_link_is_encrypted_at_rest()
    {
        await using var data = new TestData(factory);
        var (_, patientId) = await data.CreateAccountAsync(Roles.Patient);
        var (doctorUser, doctorId) = await data.CreateAccountAsync(Roles.Doctor);
        var id = await InsertAppointmentAsync(doctorId, patientId, TestData.At(22, 10));
        var doctor = await SignedIn(factory, doctorUser);
        Assert.Equal(HttpStatusCode.OK, (await doctor.PutAsJsonAsync($"/api/appointments/{id}/meeting-link", new { url = Link })).StatusCode);

        await using var raw = factory.CreateDbContext();
        var stored = await raw.Database.SqlQuery<string>($"SELECT Url AS [Value] FROM AppointmentMeetingLinks WHERE AppointmentId = {id}").SingleAsync();
        Assert.DoesNotContain(MeetingNumber, stored);
        Assert.DoesNotContain("zoom", stored, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Link, (await raw.AppointmentMeetingLinks.AsNoTracking().SingleAsync(x => x.AppointmentId == id)).Url);
    }

    [Fact]
    public async Task Patient_and_assigned_doctor_join_only_inside_the_window_even_while_payment_is_pending()
    {
        await using var data = new TestData(factory);
        var (patientUser, patientId) = await data.CreateAccountAsync(Roles.Patient);
        var (otherPatientUser, _) = await data.CreateAccountAsync(Roles.Patient);
        var (doctorUser, doctorId) = await data.CreateAccountAsync(Roles.Doctor);
        var (adminUser, _) = await data.CreateAccountAsync(Roles.Admin);
        var nowId = await InsertAppointmentAsync(doctorId, patientId, CurrentGridSlot());
        var laterId = await InsertAppointmentAsync(doctorId, patientId, TestData.At(23, 10));
        var inPersonId = await InsertAppointmentAsync(doctorId, patientId, TestData.At(24, 10), ConsultationType.InPerson);

        var patient = await SignedIn(factory, patientUser);
        var doctor = await SignedIn(factory, doctorUser);
        var admin = await SignedIn(factory, adminUser);
        var other = await SignedIn(factory, otherPatientUser);

        // No link yet → a clear message, no URL.
        var early = await patient.PostAsync($"/api/appointments/{nowId}/join", null);
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        Assert.Equal("no_link", (await Json(early)).GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.OK, (await doctor.PutAsJsonAsync($"/api/appointments/{nowId}/meeting-link", new { url = Link })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await doctor.PutAsJsonAsync($"/api/appointments/{laterId}/meeting-link", new { url = Link })).StatusCode);

        var join = await patient.PostAsync($"/api/appointments/{nowId}/join", null);
        Assert.Equal(HttpStatusCode.OK, join.StatusCode);
        var info = await Json(join);
        Assert.Equal(Link, info.GetProperty("url").GetString());
        Assert.Equal("Pending", info.GetProperty("paymentStatus").GetString()); // joining is allowed while payment is pending
        Assert.Contains("external Zoom", info.GetProperty("notice").GetString());
        Assert.Equal(HttpStatusCode.OK, (await doctor.PostAsync($"/api/appointments/{nowId}/join", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync($"/api/appointments/{nowId}/join", null)).StatusCode); // Admin never joins
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"/api/appointments/{nowId}/join", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await (await factory.CreateApiClientAsync()).PostAsync($"/api/appointments/{nowId}/join", null)).StatusCode);

        var notOpen = await patient.PostAsync($"/api/appointments/{laterId}/join", null);
        Assert.Equal(HttpStatusCode.Conflict, notOpen.StatusCode);
        Assert.Equal("join_not_open", (await Json(notOpen)).GetProperty("code").GetString());
        Assert.DoesNotContain(MeetingNumber, await notOpen.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await patient.PostAsync($"/api/appointments/{inPersonId}/join", null)).StatusCode);

        await using var db = factory.CreateDbContext();
        Assert.True(await db.AuditLogs.AnyAsync(l => l.UserId == patientUser.Id && l.Action == "MeetingLink.Join"));
    }

    [Fact]
    public async Task Online_consultations_skip_check_in_and_the_doctor_completes_them_with_notes()
    {
        await using var data = new TestData(factory);
        var (patientUser, patientId) = await data.CreateAccountAsync(Roles.Patient);
        var (doctorUser, doctorId) = await data.CreateAccountAsync(Roles.Doctor);
        var (adminUser, _) = await data.CreateAccountAsync(Roles.Admin);
        var id = await InsertAppointmentAsync(doctorId, patientId, CurrentGridSlot());
        var doctor = await SignedIn(factory, doctorUser);
        var admin = await SignedIn(factory, adminUser);
        var patient = await SignedIn(factory, patientUser);
        Assert.Equal(HttpStatusCode.OK, (await doctor.PutAsJsonAsync($"/api/appointments/{id}/meeting-link", new { url = Link })).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/appointments/{id}/check-in", null)).StatusCode);

        var notes = await doctor.PutAsJsonAsync($"/api/appointments/{id}/medical-record", new { complaint = "Follow-up by video (fictional)", diagnosis = "Recovering well (fictional)" });
        Assert.Equal(HttpStatusCode.OK, notes.StatusCode);
        var done = await doctor.PostAsync($"/api/appointments/{id}/complete", null);
        Assert.Equal("Completed", (await Json(done)).GetProperty("status").GetString());
        Assert.False((await Json(done)).GetProperty("hasMeetingLink").GetBoolean());

        // The link is deleted when the consultation is completed; joining is closed.
        await using var db = factory.CreateDbContext();
        Assert.False(await db.AppointmentMeetingLinks.AnyAsync(x => x.AppointmentId == id));
        Assert.Equal(HttpStatusCode.Conflict, (await patient.PostAsync($"/api/appointments/{id}/join", null)).StatusCode);

        // The database itself refuses a physical check-in for an online consultation.
        var row = await db.Appointments.SingleAsync(a => a.Id == id);
        row.Status = AppointmentStatus.CheckedIn; row.CheckedInAt = DateTimeOffset.UtcNow;
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("CK_Appointments_OnlineNoCheckIn", ex.InnerException!.Message);
    }

    [Fact]
    public async Task Cancelling_an_online_consultation_deletes_its_link()
    {
        await using var data = new TestData(factory);
        var (_, patientId) = await data.CreateAccountAsync(Roles.Patient);
        var (doctorUser, doctorId) = await data.CreateAccountAsync(Roles.Doctor);
        var (adminUser, _) = await data.CreateAccountAsync(Roles.Admin);
        var id = await InsertAppointmentAsync(doctorId, patientId, TestData.At(25, 11));
        Assert.Equal(HttpStatusCode.OK, (await (await SignedIn(factory, doctorUser)).PutAsJsonAsync($"/api/appointments/{id}/meeting-link", new { url = Link })).StatusCode);

        var cancel = await (await SignedIn(factory, adminUser)).PostAsJsonAsync($"/api/appointments/{id}/cancel", new { reason = "Clinic closed (test)" });
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        await using var db = factory.CreateDbContext();
        Assert.False(await db.AppointmentMeetingLinks.AnyAsync(x => x.AppointmentId == id));
        Assert.Null((await db.Appointments.SingleAsync(a => a.Id == id)).MeetingLinkUpdatedAtUtc);

        // Phase 6: nothing can be read back or re-added after cancellation.
        var doctor = await SignedIn(factory, doctorUser);
        var info = await doctor.GetFromJsonAsync<JsonElement>($"/api/appointments/{id}/meeting-link");
        Assert.False(info.GetProperty("hasLink").GetBoolean());
        Assert.Equal(JsonValueKind.Null, info.GetProperty("url").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, (await doctor.PutAsJsonAsync($"/api/appointments/{id}/meeting-link", new { url = Link })).StatusCode);
    }

    [Fact]
    public async Task Rescheduling_an_online_consultation_keeps_the_link_and_asks_the_doctor_to_move_the_zoom_meeting()
    {
        await using var data = new TestData(factory);
        var (patientUser, _) = await data.CreateAccountAsync(Roles.Patient);
        var (doctorUser, doctorId) = await data.CreateAccountAsync(Roles.Doctor, withAllDaySessions: true);
        var (adminUser, _) = await data.CreateAccountAsync(Roles.Admin);
        var patient = await SignedIn(factory, patientUser);
        var start = await FreeSlot(patient, doctorId, 60);
        var id = (await Json(await patient.PostAsJsonAsync("/api/appointments", new { doctorId, startAt = start, consultationType = "Online" }))).GetProperty("id").GetInt32();
        var doctor = await SignedIn(factory, doctorUser);
        Assert.Equal(HttpStatusCode.OK, (await doctor.PutAsJsonAsync($"/api/appointments/{id}/meeting-link", new { url = Link })).StatusCode);

        var admin = await SignedIn(factory, adminUser);
        var later = await FreeSlot(admin, doctorId, 180);
        var moved = await admin.PostAsJsonAsync($"/api/appointments/{id}/reschedule", new { startAt = later });
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        var dto = await Json(moved);
        Assert.True(dto.GetProperty("hasMeetingLink").GetBoolean());
        Assert.Equal(later.AddMinutes(-15), dto.GetProperty("joinOpensAt").GetDateTimeOffset());

        await using var db = factory.CreateDbContext();
        var doctorNote = await db.Notifications.Where(n => n.AppointmentId == id && n.Type == "AppointmentRescheduled" && n.UserId == doctorUser.Id).SingleAsync();
        Assert.Contains("change the meeting time in Zoom", doctorNote.Message);
        Assert.DoesNotContain(MeetingNumber, doctorNote.Message);
    }

    [Fact]
    public async Task Meeting_link_never_appears_in_lists_dashboards_reports_csv_notifications_or_messages()
    {
        await using var data = new TestData(factory);
        var (patientUser, patientId) = await data.CreateAccountAsync(Roles.Patient);
        var (doctorUser, doctorId) = await data.CreateAccountAsync(Roles.Doctor);
        var (adminUser, _) = await data.CreateAccountAsync(Roles.Admin);
        var start = CurrentGridSlot();
        var id = await InsertAppointmentAsync(doctorId, patientId, start);
        var patient = await SignedIn(factory, patientUser);
        var doctor = await SignedIn(factory, doctorUser);
        var admin = await SignedIn(factory, adminUser);
        Assert.Equal(HttpStatusCode.OK, (await doctor.PutAsJsonAsync($"/api/appointments/{id}/meeting-link", new { url = Link })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/appointments/{id}/reminders", null)).StatusCode);

        var day = $"{start:yyyy-MM-dd}";
        var responses = new List<string>();
        foreach (var (client, url) in new (HttpClient, string)[]
        {
            (patient, "/api/appointments"), (patient, $"/api/appointments/{id}"), (patient, "/api/dashboard/patient"), (patient, "/api/notifications"),
            (doctor, "/api/appointments"), (doctor, "/api/dashboard/doctor"), (doctor, $"/api/reports/summary?from={day}&to={day}"), (doctor, "/api/notifications"),
            (admin, $"/api/appointments?date={day}"), (admin, "/api/dashboard/admin"), (admin, $"/api/reports/summary?from={day}&to={day}"),
            (admin, $"/api/reports/appointments.csv?from={day}&to={day}"), (admin, "/api/messages"),
        })
        {
            var r = await client.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            responses.Add(url + " => " + await r.Content.ReadAsStringAsync());
        }
        Assert.All(responses, body => Assert.DoesNotContain(MeetingNumber, body));
        Assert.Contains(responses, body => body.StartsWith("/api/reports/appointments.csv") && body.Contains("ConsultationType") && body.Contains("Online"));
        var adminDash = await admin.GetFromJsonAsync<JsonElement>("/api/dashboard/admin");
        Assert.True(adminDash.GetProperty("onlineToday").GetInt32() >= 1);
        Assert.Contains(adminDash.GetProperty("today").EnumerateArray(), a => a.GetProperty("id").GetInt32() == id && a.GetProperty("consultationType").GetString() == "Online");

        await using var db = factory.CreateDbContext();
        Assert.False(await db.Notifications.AnyAsync(n => n.Message.Contains(MeetingNumber)));
        Assert.False(await db.OutboundMessages.AnyAsync(m => m.Body.Contains(MeetingNumber)));
        Assert.True(await db.OutboundMessages.AnyAsync(m => m.AppointmentId == id && m.Body.Contains("online consultation")));
        Assert.False(await db.AuditLogs.AnyAsync(l => l.EntityId != null && l.EntityId.Contains(MeetingNumber)));
    }
}
