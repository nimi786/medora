using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Medora.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Medora.Tests.Infrastructure;

/// <summary>
/// Boots the real API against the dedicated SQL Server LocalDB integration-test database "MedoraTest".
/// It never touches MedoraDev, and it never drops or resets any database: it only applies pending migrations.
/// Before any test data is written, the database identity is verified (DB_NAME() must be MedoraTest).
/// </summary>
public partial class MedoraApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestDatabase = "MedoraTest";
    public const string TestConnectionString =
        @"Server=(localdb)\MSSQLLocalDB;Database=MedoraTest;Trusted_Connection=True;TrustServerCertificate=True;Application Name=Medora.Tests";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // UseSetting is applied before Program.cs reads configuration (ConfigureAppConfiguration would be too late).
        builder.UseSetting("ConnectionStrings:Medora", TestConnectionString);
        builder.UseSetting("Reminders:Enabled", "false");          // tests call ReminderService.RunOnceAsync explicitly
        builder.UseSetting("Auth:AuthRequestsPerMinute", "100000"); // rate limiting has its own dedicated test
        builder.UseSetting("Auth:ResendCooldownSeconds", "0");
        builder.UseSetting("DevMailbox:Enabled", "true");           // capture simulated emails in memory (endpoint is NOT mapped outside Development)
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MedoraDbContext>();
        await AssertTestDatabaseAsync(db);
        await db.Database.MigrateAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;

    public static async Task AssertTestDatabaseAsync(MedoraDbContext db)
    {
        var name = db.Database.GetDbConnection().Database;
        if (!string.Equals(name, TestDatabase, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Refusing to run tests against database '{name}'. Only {TestDatabase} is allowed.");
        if (await db.Database.CanConnectAsync())
        {
            var live = await db.Database.SqlQueryRaw<string>("SELECT DB_NAME() AS [Value]").SingleAsync();
            if (!string.Equals(live, TestDatabase, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Connected database is '{live}', expected {TestDatabase}.");
        }
    }

    public MedoraDbContext CreateDbContext() =>
        Services.CreateScope().ServiceProvider.GetRequiredService<MedoraDbContext>();

    /// <summary>HTTPS client with a cookie jar that automatically echoes the XSRF-TOKEN cookie in X-XSRF-TOKEN (like Angular).</summary>
    public static async Task<HttpClient> CreateApiClientAsync(WebApplicationFactory<Program> factory, bool primeAntiforgery = true)
    {
        var client = factory.CreateDefaultClient(new Uri("https://localhost"), new XsrfHandler(), new CookieContainerHandler());
        if (primeAntiforgery) (await client.GetAsync("/api/auth/antiforgery")).EnsureSuccessStatusCode();
        return client;
    }

    public Task<HttpClient> CreateApiClientAsync(bool primeAntiforgery = true) => CreateApiClientAsync(this, primeAntiforgery);

    private sealed partial class XsrfHandler : DelegatingHandler
    {
        private string? _token;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (_token is not null && request.Method != HttpMethod.Get) request.Headers.TryAddWithoutValidation("X-XSRF-TOKEN", _token);
            var response = await base.SendAsync(request, ct);
            if (response.Headers.TryGetValues("Set-Cookie", out var cookies))
                foreach (var c in cookies)
                    if (XsrfCookie().Match(c) is { Success: true } m) _token = Uri.UnescapeDataString(m.Groups[1].Value);
            return response;
        }

        [GeneratedRegex("^XSRF-TOKEN=([^;]+)")]
        private static partial Regex XsrfCookie();
    }
}

[CollectionDefinition(Name)]
public class DatabaseCollection : ICollectionFixture<MedoraApiFactory>
{
    public const string Name = "SQL Server integration";
}

public static class HttpExtensions
{
    public static async Task<HttpResponseMessage> LoginAsync(this HttpClient c, string email, string password, bool remember = false) =>
        await c.PostAsJsonAsync("/api/auth/login", new { email, password, rememberMe = remember });
}
