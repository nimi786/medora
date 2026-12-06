using Medora.Api.Domain;
using Medora.Tests.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Medora.Tests;

/// <summary>
/// Proves the database-level safeguards against the real SQL Server engine (not mocks).
/// </summary>
[Collection(DatabaseCollection.Name)]
public class SchemaConstraintTests(MedoraApiFactory factory)
{
    [Fact]
    public async Task Overlapping_appointment_for_same_doctor_is_rejected_by_the_database()
    {
        await using var data = new TestData(factory);
        var doctor = await data.CreateDoctorAsync();
        var p1 = await data.CreatePatientAsync();
        var p2 = await data.CreatePatientAsync();

        await using (var db = factory.CreateDbContext())
        {
            db.Appointments.Add(TestData.NewAppointment(doctor.Id, p1.Id, TestData.At(0, 10, 0)));
            await db.SaveChangesAsync();
        }

        // 10:15–10:45 overlaps 10:00–10:30 without sharing the same start time.
        await using var db2 = factory.CreateDbContext();
        db2.Appointments.Add(TestData.NewAppointment(doctor.Id, p2.Id, TestData.At(0, 10, 15)));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
        Assert.Contains("UX_TimeBlocks_Doctor", ex.InnerException?.Message);
    }

    [Fact]
    public async Task Patient_cannot_hold_two_overlapping_appointments_with_different_doctors()
    {
        await using var data = new TestData(factory);
        var d1 = await data.CreateDoctorAsync();
        var d2 = await data.CreateDoctorAsync();
        var patient = await data.CreatePatientAsync();

        await using (var db = factory.CreateDbContext())
        {
            db.Appointments.Add(TestData.NewAppointment(d1.Id, patient.Id, TestData.At(1, 9, 0)));
            await db.SaveChangesAsync();
        }

        await using var db2 = factory.CreateDbContext();
        db2.Appointments.Add(TestData.NewAppointment(d2.Id, patient.Id, TestData.At(1, 9, 0)));
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
        Assert.Contains("UX_TimeBlocks_Patient", ex.InnerException?.Message);
    }

    [Fact]
    public async Task Adjacent_appointments_are_allowed_and_cancelled_slots_can_be_rebooked()
    {
        await using var data = new TestData(factory);
        var doctor = await data.CreateDoctorAsync();
        var p1 = await data.CreatePatientAsync();
        var p2 = await data.CreatePatientAsync();
        var p3 = await data.CreatePatientAsync();

        await using var db = factory.CreateDbContext();
        var first = TestData.NewAppointment(doctor.Id, p1.Id, TestData.At(2, 14, 0));
        db.Appointments.Add(first);
        db.Appointments.Add(TestData.NewAppointment(doctor.Id, p2.Id, TestData.At(2, 14, 30))); // touches, no overlap
        await db.SaveChangesAsync();

        // Cancelling releases the time blocks (this is what the booking service will do in Phase 4).
        first.Status = AppointmentStatus.Cancelled;
        first.TimeBlocks.Clear();
        await db.SaveChangesAsync();

        await using var db2 = factory.CreateDbContext();
        db2.Appointments.Add(TestData.NewAppointment(doctor.Id, p3.Id, TestData.At(2, 14, 0)));
        await db2.SaveChangesAsync(); // must not throw
    }

    [Fact]
    public async Task Concurrent_overlapping_bookings_allow_exactly_one_winner()
    {
        await using var data = new TestData(factory);
        var doctor = await data.CreateDoctorAsync();
        var patients = new List<Patient>();
        for (var i = 0; i < 8; i++) patients.Add(await data.CreatePatientAsync());

        // Eight patients race for overlapping times (11:00, 11:15, 11:00 …) at the same moment.
        var start = TestData.At(3, 11, 0);
        var attempts = patients.Select((p, i) => Task.Run(async () =>
        {
            await using var db = factory.CreateDbContext();
            db.Appointments.Add(TestData.NewAppointment(doctor.Id, p.Id, start.AddMinutes(i % 2 == 0 ? 0 : 15)));
            try { await db.SaveChangesAsync(); return true; }
            catch (DbUpdateException) { return false; }
        }));
        var results = await Task.WhenAll(attempts);

        Assert.Equal(1, results.Count(r => r));
        await using var check = factory.CreateDbContext();
        Assert.Equal(1, await check.Appointments.CountAsync(a => a.DoctorId == doctor.Id));
    }

    [Fact]
    public async Task Off_grid_appointment_times_are_rejected_by_check_constraint()
    {
        await using var data = new TestData(factory);
        var doctor = await data.CreateDoctorAsync();
        var patient = await data.CreatePatientAsync();

        await using var db = factory.CreateDbContext();
        var start = TestData.At(4, 10, 0).AddMinutes(7);
        db.Appointments.Add(new Appointment
        {
            Reference = "T-" + Guid.NewGuid().ToString("N")[..16], DoctorId = doctor.Id, PatientId = patient.Id,
            StartAt = start, EndAt = start.AddMinutes(30), BookedByUserId = Guid.Empty
        });
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Contains("CK_Appointments_Grid", ex.InnerException?.Message);
    }

    [Fact]
    public async Task Overlapping_doctor_sessions_are_rejected_by_trigger()
    {
        await using var data = new TestData(factory);
        var doctor = await data.CreateDoctorAsync();
        var from = DateOnly.FromDateTime(DateTime.Today);

        await using var db = factory.CreateDbContext();
        db.DoctorSessions.Add(new DoctorSession
        {
            DoctorId = doctor.Id, DayOfWeek = DayOfWeek.Monday, StartTime = new(9, 0), EndTime = new(12, 0), EffectiveFrom = from
        });
        db.DoctorSessions.Add(new DoctorSession  // afternoon session: no overlap, allowed
        {
            DoctorId = doctor.Id, DayOfWeek = DayOfWeek.Monday, StartTime = new(14, 0), EndTime = new(16, 0), EffectiveFrom = from
        });
        await db.SaveChangesAsync();

        await using var db2 = factory.CreateDbContext();
        db2.DoctorSessions.Add(new DoctorSession
        {
            DoctorId = doctor.Id, DayOfWeek = DayOfWeek.Monday, StartTime = new(11, 30), EndTime = new(13, 0), EffectiveFrom = from
        });
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
        Assert.IsType<SqlException>(ex.InnerException);
        Assert.Equal(50001, ((SqlException)ex.InnerException!).Number);
    }

    [Fact]
    public async Task Overlapping_doctor_leave_is_rejected_by_trigger()
    {
        await using var data = new TestData(factory);
        var doctor = await data.CreateDoctorAsync();

        await using var db = factory.CreateDbContext();
        db.DoctorLeaves.Add(new DoctorLeave { DoctorId = doctor.Id, StartAt = TestData.At(5, 0), EndAt = TestData.At(6, 0) });
        await db.SaveChangesAsync();

        await using var db2 = factory.CreateDbContext();
        db2.DoctorLeaves.Add(new DoctorLeave { DoctorId = doctor.Id, StartAt = TestData.At(5, 12), EndAt = TestData.At(7, 0) });
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
        Assert.Equal(50002, ((SqlException)ex.InnerException!).Number);
    }

    [Fact]
    public async Task Only_one_successful_payment_per_appointment()
    {
        await using var data = new TestData(factory);
        var doctor = await data.CreateDoctorAsync();
        var patient = await data.CreatePatientAsync();

        await using var db = factory.CreateDbContext();
        var appt = TestData.NewAppointment(doctor.Id, patient.Id, TestData.At(8, 9, 0));
        db.Appointments.Add(appt);
        appt.Payments.Add(new Payment { Amount = 2500m, Method = PaymentMethod.SimulatedCard, Status = PaymentStatus.Failed, TransactionReference = "TX-" + Guid.NewGuid().ToString("N")[..20] });
        appt.Payments.Add(new Payment { Amount = 2500m, Method = PaymentMethod.SimulatedCard, Status = PaymentStatus.Succeeded, TransactionReference = "TX-" + Guid.NewGuid().ToString("N")[..20] });
        await db.SaveChangesAsync();

        await using var db2 = factory.CreateDbContext();
        db2.Payments.Add(new Payment { AppointmentId = appt.Id, Amount = 2500m, Method = PaymentMethod.Cash, Status = PaymentStatus.Succeeded, TransactionReference = "TX-" + Guid.NewGuid().ToString("N")[..20] });
        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
        Assert.Contains("UX_Payments_OneSucceeded", ex.InnerException?.Message);
    }

    [Fact]
    public async Task Medical_record_text_is_encrypted_at_rest_and_readable_through_ef()
    {
        await using var data = new TestData(factory);
        var doctor = await data.CreateDoctorAsync();
        var patient = await data.CreatePatientAsync();
        const string diagnosis = "Fictional test diagnosis: seasonal allergy";

        await using var db = factory.CreateDbContext();
        var appt = TestData.NewAppointment(doctor.Id, patient.Id, TestData.At(9, 9, 0));
        db.Appointments.Add(appt);
        await db.SaveChangesAsync();
        var record = new MedicalRecord { AppointmentId = appt.Id, PatientId = patient.Id, DoctorId = doctor.Id, Diagnosis = diagnosis };
        db.MedicalRecords.Add(record);
        await db.SaveChangesAsync();

        await using var raw = factory.CreateDbContext();
        var stored = await raw.Database
            .SqlQuery<string>($"SELECT Diagnosis AS [Value] FROM MedicalRecords WHERE Id = {record.Id}")
            .SingleAsync();
        Assert.NotEqual(diagnosis, stored);
        Assert.DoesNotContain("allergy", stored);

        var roundTrip = await raw.MedicalRecords.AsNoTracking().SingleAsync(m => m.Id == record.Id);
        Assert.Equal(diagnosis, roundTrip.Diagnosis);
    }
}
