using System.Net;
using System.Net.Http.Json;
using Medora.Api.Features.Health;
using Medora.Tests.Infrastructure;

namespace Medora.Tests;

[Collection(DatabaseCollection.Name)]
public class HealthEndpointTests(MedoraApiFactory factory)
{
    [Fact]
    public async Task Health_reports_healthy_sql_server_at_compatibility_level_150()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<HealthResponse>();
        Assert.NotNull(body);
        Assert.Equal("Healthy", body.Status);
        Assert.True(body.Database.CanConnect);
        Assert.Equal("MedoraTest", body.Database.Name);
        Assert.Equal(150, body.Database.CompatibilityLevel);
        Assert.Equal(0, body.Database.PendingMigrations);
        Assert.Equal("Asia/Colombo", body.TimeZone);
        Assert.Equal(TimeSpan.FromHours(5.5), body.ClinicTime.Offset);
    }
}
