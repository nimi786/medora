using Medora.Api.Data;
using Medora.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Medora.Api.Features.Health;

public record DatabaseHealth(bool CanConnect, string? Name, int? CompatibilityLevel, string? ServerVersion, int PendingMigrations);
public record HealthResponse(string Status, string Service, DateTimeOffset ClinicTime, string TimeZone, DatabaseHealth Database);

public static class HealthEndpoints
{
    public static void MapHealthEndpoints(this RouteGroupBuilder api)
    {
        // Anonymous, read-only. Exposes no personal data.
        api.MapGet("/health", async (MedoraDbContext db, IOptions<ClinicOptions> clinic, CancellationToken ct) =>
        {
            var options = clinic.Value;
            var now = options.ClinicNow(TimeProvider.System);
            try
            {
                if (!await db.Database.CanConnectAsync(ct))
                    return Results.Json(Unhealthy(now, options), statusCode: StatusCodes.Status503ServiceUnavailable);

                var info = await db.Database
                    .SqlQueryRaw<DbInfo>("SELECT DB_NAME() AS Name, CAST(compatibility_level AS int) AS CompatibilityLevel, " +
                                         "CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(50)) AS ServerVersion " +
                                         "FROM sys.databases WHERE name = DB_NAME()")
                    .SingleAsync(ct);
                var pending = (await db.Database.GetPendingMigrationsAsync(ct)).Count();

                var status = pending == 0 ? "Healthy" : "Degraded";
                return Results.Ok(new HealthResponse(status, "Medora.Api", now, options.TimeZoneId,
                    new DatabaseHealth(true, info.Name, info.CompatibilityLevel, info.ServerVersion, pending)));
            }
            catch (Exception)
            {
                return Results.Json(Unhealthy(now, options), statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        })
        .WithName("GetHealth")
        .AllowAnonymous();
    }

    private static HealthResponse Unhealthy(DateTimeOffset now, ClinicOptions o) =>
        new("Unhealthy", "Medora.Api", now, o.TimeZoneId, new DatabaseHealth(false, null, null, null, 0));

    private sealed record DbInfo(string Name, int CompatibilityLevel, string ServerVersion);
}
