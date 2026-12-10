using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Medora.Api.Infrastructure.OpenApi;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Medora.Tests;

/// <summary>
/// Boots the API in a given environment WITHOUT using any database: demo seeding and reminders are switched off, and the
/// requests below (OpenAPI document, Swagger UI files, anonymous rejection, antiforgery rejection) never open a
/// connection. The connection string points at MedoraTest only so that startup configuration is complete.
/// Data Protection keys go to a temporary folder, never to the developer's real key ring.
/// </summary>
public class NoDatabaseApiFactory(string environment) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:Medora", Infrastructure.MedoraApiFactory.TestConnectionString);
        builder.UseSetting("DemoData:SeedOnStartup", "false");
        builder.UseSetting("Reminders:Enabled", "false");
        builder.UseSetting("DataProtection:KeyDirectory", Path.Combine(Path.GetTempPath(), "medora-openapi-tests-keys"));
    }

    public HttpClient CreateHttpsClient() => CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
}

public sealed class DevelopmentApiFactory() : NoDatabaseApiFactory("Development");
public sealed class ProductionApiFactory() : NoDatabaseApiFactory("Production");

public partial class OpenApiDevelopmentTests(DevelopmentApiFactory factory) : IClassFixture<DevelopmentApiFactory>
{
    /// <summary>The number of application endpoints under /api described in OpenAPI (the dev mailbox is excluded on purpose).</summary>
    private const int ExpectedDocumentedEndpoints = 62;

    private async Task<JsonDocument> GetDocumentAsync()
    {
        var response = await factory.CreateHttpsClient().GetAsync(MedoraOpenApi.DocumentUrl);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("application/json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private static IEnumerable<(string Key, JsonElement Operation)> Operations(JsonDocument doc)
    {
        foreach (var path in doc.RootElement.GetProperty("paths").EnumerateObject())
            foreach (var op in path.Value.EnumerateObject())
                if (op.Name is "get" or "post" or "put" or "patch" or "delete")
                    yield return ($"{op.Name.ToUpperInvariant()} {path.Name}", op.Value);
    }

    [GeneratedRegex(@":[^}]+")]
    private static partial Regex RouteConstraint();

    /// <summary>All registered /api endpoints, as "METHOD /route" (constraints removed), split by ExcludeFromDescription.</summary>
    private (HashSet<string> Described, HashSet<string> Excluded) RegisteredApiEndpoints()
    {
        _ = factory.Server; // make sure the app is built
        var described = new HashSet<string>(); var excluded = new HashSet<string>();
        foreach (var e in factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            var route = "/" + RouteConstraint().Replace(e.RoutePattern.RawText ?? "", "").Trim('/');
            if (!route.StartsWith("/api/", StringComparison.Ordinal)) continue;
            var isExcluded = e.Metadata.GetMetadata<IExcludeFromDescriptionMetadata>()?.ExcludeFromDescription == true;
            foreach (var m in e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [])
                (isExcluded ? excluded : described).Add($"{m} {route}");
        }
        return (described, excluded);
    }

    [Fact]
    public async Task OpenApi_document_is_valid_json_with_the_medora_title_and_version()
    {
        using var doc = await GetDocumentAsync();
        var root = doc.RootElement;
        Assert.StartsWith("3.", root.GetProperty("openapi").GetString());
        Assert.Equal("MEDORA Smart Clinic Appointment System API", root.GetProperty("info").GetProperty("title").GetString());
        Assert.Equal("1.0", root.GetProperty("info").GetProperty("version").GetString());
        var schemes = root.GetProperty("components").GetProperty("securitySchemes");
        Assert.Equal("cookie", schemes.GetProperty(MedoraOpenApi.CookieScheme).GetProperty("in").GetString());
        Assert.Equal("Medora.Auth", schemes.GetProperty(MedoraOpenApi.CookieScheme).GetProperty("name").GetString());
        Assert.Equal("X-XSRF-TOKEN", schemes.GetProperty(MedoraOpenApi.XsrfScheme).GetProperty("name").GetString());
        Assert.False(schemes.TryGetProperty("Bearer", out _)); // cookie authentication only, no JWT/bearer scheme
        // Numbers are documented as plain integer/number types (no ["integer","string"] + regex pattern).
        // Module tags: only the documented modules, each with a description, in the catalog order.
        var tags = root.GetProperty("tags").EnumerateArray().ToList();
        Assert.Equal(OpenApiEndpointCatalog.Modules.Select(m => m.Name), tags.Select(t => t.GetProperty("name").GetString()));
        Assert.All(tags, t => Assert.False(string.IsNullOrWhiteSpace(t.GetProperty("description").GetString())));
        var raw = root.GetRawText();
        var at = raw.IndexOf("(?:0|[1-9]", StringComparison.Ordinal);
        Assert.True(at < 0, at < 0 ? "" : raw[Math.Max(0, at - 100)..Math.Min(raw.Length, at + 300)]);
        Assert.Equal("integer", root.GetProperty("components").GetProperty("schemas").GetProperty("AppointmentDto")
            .GetProperty("properties").GetProperty("id").GetProperty("type").GetString());
    }

    [Fact]
    public async Task Every_registered_api_endpoint_is_in_the_document_exactly_once_and_nothing_else_is()
    {
        using var doc = await GetDocumentAsync();
        var documented = Operations(doc).Select(o => o.Key).ToList();
        var (described, excluded) = RegisteredApiEndpoints();

        Assert.Equal(documented.Count, documented.Distinct().Count());               // no duplicate operations
        Assert.Equal(described.OrderBy(x => x), documented.OrderBy(x => x));          // same set of METHOD + route
        Assert.Equal(ExpectedDocumentedEndpoints, documented.Count);
        Assert.Equal(["GET /api/dev/mailbox"], excluded.ToArray());                    // the only intentional exclusion
        Assert.Equal(documented.Count, OpenApiEndpointCatalog.Entries.Count);          // no stale catalog entries
    }

    [Fact]
    public async Task Every_operation_has_a_summary_description_module_tag_and_success_response()
    {
        using var doc = await GetDocumentAsync();
        var modules = OpenApiEndpointCatalog.Modules.Select(m => m.Name).ToHashSet();
        var operationIds = new HashSet<string>();
        foreach (var (key, op) in Operations(doc))
        {
            var summary = op.GetProperty("summary").GetString();
            Assert.False(string.IsNullOrWhiteSpace(summary), key);
            Assert.True(summary != MedoraOpenApi.Undocumented, op.GetProperty("description").GetString());
            Assert.Contains("**Authentication:**", op.GetProperty("description").GetString());
            var tags = op.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).ToList();
            Assert.Single(tags);
            Assert.Contains(tags[0]!, modules);
            Assert.True(operationIds.Add(op.GetProperty("operationId").GetString()!), $"duplicate operationId on {key}");
            Assert.Contains(op.GetProperty("responses").EnumerateObject(), r => r.Name.StartsWith('2'));
        }
    }

    [Fact]
    public async Task Security_requirements_match_the_real_authorization_metadata()
    {
        using var doc = await GetDocumentAsync();
        var ops = Operations(doc).ToDictionary(o => o.Key, o => o.Operation);

        static HashSet<string> Schemes(JsonElement op) => op.TryGetProperty("security", out var s)
            ? s.EnumerateArray().SelectMany(r => r.EnumerateObject().Select(p => p.Name)).ToHashSet() : [];

        // Anonymous endpoints: no cookie requirement. State-changing ones still need the antiforgery header.
        Assert.Empty(Schemes(ops["GET /api/health"]));
        Assert.Empty(Schemes(ops["GET /api/auth/antiforgery"]));
        Assert.Equal([MedoraOpenApi.XsrfScheme], Schemes(ops["POST /api/auth/login"]));
        // Protected endpoints: cookie, plus antiforgery when state-changing.
        Assert.Equal([MedoraOpenApi.CookieScheme], Schemes(ops["GET /api/appointments"]));
        Assert.Equal(new HashSet<string> { MedoraOpenApi.CookieScheme, MedoraOpenApi.XsrfScheme }, Schemes(ops["POST /api/appointments"]));
        foreach (var (key, op) in ops)
            if (!key.StartsWith("GET ")) Assert.True(Schemes(op).Contains(MedoraOpenApi.XsrfScheme), key);

        // Role text comes from the endpoint metadata.
        Assert.Contains("**Allowed roles:** Patient, Admin.", ops["POST /api/appointments"].GetProperty("description").GetString());
        Assert.Contains("**Allowed roles:** Doctor.", ops["GET /api/patients/{patientId}/history"].GetProperty("description").GetString());
        Assert.Contains("**Allowed roles:** Admin.", ops["POST /api/users/{userId}/deactivate"].GetProperty("description").GetString());
        Assert.True(ops["GET /api/appointments/{id}/medical-record"].GetProperty("responses").TryGetProperty("403", out _));
    }

    [Fact]
    public async Task Swagger_ui_is_served_in_development_and_adds_the_xsrf_header_only_for_unsafe_same_origin_api_calls()
    {
        var client = factory.CreateHttpsClient();
        var page = await client.GetAsync("/swagger/index.html");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("swagger-ui", html);

        // The UI configuration (document URL and request interceptor) is served with the page assets.
        var config = html;
        var js = await client.GetAsync("/swagger/index.js");
        if (js.StatusCode == HttpStatusCode.OK) config += await js.Content.ReadAsStringAsync();
        Assert.Contains(MedoraOpenApi.DocumentUrl, config);
        Assert.Contains("X-XSRF-TOKEN", config);
        Assert.Contains("window.location.origin", config);
        Assert.DoesNotContain("Medora.Auth", MedoraOpenApi.XsrfRequestInterceptor); // never touches the auth cookie
    }

    [Fact]
    public async Task Protected_endpoints_still_reject_anonymous_callers_and_requests_without_antiforgery_token()
    {
        var client = factory.CreateHttpsClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/appointments")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);

        var logout = await client.PostAsync("/api/auth/logout", null); // anonymous endpoint, but no X-XSRF-TOKEN header
        Assert.Equal(HttpStatusCode.BadRequest, logout.StatusCode);
        Assert.Contains("antiforgery", await logout.Content.ReadAsStringAsync());
    }
}

public class OpenApiProductionTests(ProductionApiFactory factory) : IClassFixture<ProductionApiFactory>
{
    [Theory]
    [InlineData("/swagger/index.html")]
    [InlineData("/swagger")]
    [InlineData("/openapi/v1.json")]
    public async Task Swagger_ui_and_openapi_document_are_not_exposed_outside_development(string path)
    {
        var response = await factory.CreateHttpsClient().GetAsync(path);
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.MovedPermanently or HttpStatusCode.TemporaryRedirect);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("swagger-ui", body);
        Assert.DoesNotContain("\"openapi\"", body);
    }
}
