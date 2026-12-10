using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Medora.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;

namespace Medora.Api.Infrastructure.OpenApi;

/// <summary>
/// OpenAPI document (Microsoft.AspNetCore.OpenApi) and Swagger UI (Swashbuckle.AspNetCore.SwaggerUI, UI only).
/// Both are mapped in the Development environment only (see Program.cs). Nothing here changes authentication,
/// authorization, antiforgery or any endpoint's behaviour: it only describes the existing API.
/// </summary>
public static class MedoraOpenApi
{
    public const string DocumentName = "v1";
    public const string DocumentUrl = "/openapi/v1.json";
    public const string SwaggerRoutePrefix = "swagger";
    public const string CookieScheme = "medoraCookie";
    public const string XsrfScheme = "xsrfHeader";
    public const string Undocumented = "UNDOCUMENTED";

    private static readonly Dictionary<string, string[]> PolicyRoles = new()
    {
        [Policies.Patient] = [Roles.Patient],
        [Policies.Doctor] = [Roles.Doctor],
        [Policies.Admin] = [Roles.Admin],
        [Policies.Staff] = [Roles.Doctor, Roles.Admin],
    };

    public static IServiceCollection AddMedoraOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(DocumentName, o =>
        {
            o.AddDocumentTransformer((document, _, _) => { DescribeDocument(document); return Task.CompletedTask; });
            o.AddOperationTransformer(DescribeOperationAsync);
            o.AddSchemaTransformer((schema, _, _) => { SimplifyNumbers(schema); return Task.CompletedTask; });
        });

    /// <summary>
    /// The web JSON defaults also ACCEPT numbers written as strings, so the generator describes every number as
    /// ["integer","string"] with a regex pattern. The API always WRITES real JSON numbers, and clients should send numbers,
    /// so the document shows plain integer/number types. Documentation only; serialization is unchanged.
    /// </summary>
    private static void SimplifyNumbers(IOpenApiSchema? candidate, HashSet<IOpenApiSchema>? seen = null)
    {
        if (candidate is not OpenApiSchema schema) return; // references are simplified where they are defined
        seen ??= new HashSet<IOpenApiSchema>(ReferenceEqualityComparer.Instance);
        if (!seen.Add(schema)) return;
        if (schema.Type is { } type && (type.HasFlag(JsonSchemaType.Integer) || type.HasFlag(JsonSchemaType.Number)))
        {
            schema.Type = type & ~JsonSchemaType.String;
            if (schema.Pattern?.StartsWith("^-?(?:0|[1-9]", StringComparison.Ordinal) == true) schema.Pattern = null;
        }
        foreach (var child in schema.Properties?.Values ?? Enumerable.Empty<IOpenApiSchema>()) SimplifyNumbers(child, seen);
        SimplifyNumbers(schema.Items, seen);
        SimplifyNumbers(schema.AdditionalProperties, seen);
        foreach (var child in (schema.AllOf ?? []).Concat(schema.AnyOf ?? []).Concat(schema.OneOf ?? [])) SimplifyNumbers(child, seen);
    }

    /// <summary>
    /// Swagger UI at /swagger, reading the existing OpenAPI document. The request interceptor copies the readable
    /// XSRF-TOKEN cookie into the X-XSRF-TOKEN header — exactly what Angular's HttpClient does — and only for
    /// same-origin, state-changing requests to /api/. It never reads the HttpOnly authentication cookie (it cannot),
    /// stores nothing and hard-codes no credential or token.
    /// </summary>
    public static IApplicationBuilder UseMedoraSwaggerUi(this IApplicationBuilder app) =>
        app.UseSwaggerUI(o =>
        {
            o.RoutePrefix = SwaggerRoutePrefix;
            o.DocumentTitle = "MEDORA API – Swagger UI (Development)";
            o.SwaggerEndpoint(DocumentUrl, "MEDORA Smart Clinic Appointment System API v1");
            o.DisplayRequestDuration();
            o.EnableTryItOutByDefault();
            o.UseRequestInterceptor(XsrfRequestInterceptor);
        });

    public const string XsrfRequestInterceptor = """
        (request) => {
          try {
            var url = new URL(request.url, window.location.origin);
            var method = (request.method || 'GET').toUpperCase();
            var unsafeMethod = ['POST', 'PUT', 'PATCH', 'DELETE'].indexOf(method) >= 0;
            if (unsafeMethod && url.origin === window.location.origin && url.pathname.indexOf('/api/') === 0) {
              var match = document.cookie.match(/(?:^|;\s*)XSRF-TOKEN=([^;]*)/);
              if (match) { request.headers['X-XSRF-TOKEN'] = decodeURIComponent(match[1]); }
            }
          } catch (e) { }
          return request;
        }
        """;

    // ---------- document ----------

    private static void DescribeDocument(OpenApiDocument document)
    {
        document.Info = new OpenApiInfo
        {
            Title = "MEDORA Smart Clinic Appointment System API",
            Version = "1.0",
            Description = """
                REST API of **Medora** ("Be Healthy, Be Happy"), the smart clinic appointment system built for Ganesa Meds (Pvt) Ltd
                (OUSL EEY4189 academic prototype, local development only). ASP.NET Core 10 Minimal APIs, EF Core 10, SQL Server LocalDB.
                Routes are not versioned; this document describes version 1.0 of the routes under `/api`.

                **Authentication:** ASP.NET Core Identity with the HttpOnly cookie `Medora.Auth` (SameSite=Strict, Secure). There is NO JWT
                or bearer token. In Swagger UI: 1) `GET /api/auth/antiforgery`, 2) `POST /api/auth/login`, 3) call the endpoints — the browser
                sends the cookie automatically, and this page copies the `XSRF-TOKEN` cookie into the `X-XSRF-TOKEN` header of every
                POST/PUT/PATCH/DELETE request. The Authorize button is NOT needed and cannot sign you in. Sign out with `POST /api/auth/logout`.

                **Roles:** Patient, Doctor, Admin (Admin = the former Receptionist role; not a superuser). Permissions and resource ownership
                are enforced on the server.

                **Simulated services:** payments, email and SMS are SIMULATED. Online consultation uses external Zoom meeting links only
                (no Zoom API or SDK). All times are clinic time Asia/Colombo (+05:30) unless the field name ends in `Utc`.

                Swagger UI and this document are available in the Development environment only.
                """,
        };

        EnsureComponents(document);
        foreach (var schema in document.Components!.Schemas?.Values ?? Enumerable.Empty<IOpenApiSchema>()) SimplifyNumbers(schema);
        foreach (var op in document.Paths.Values.SelectMany(p => p.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>()))
            foreach (var p in op.Parameters ?? []) SimplifyNumbers(p.Schema);

        // Replace the coarse code-level tags with the documented modules, in a fixed order, and only those in use.
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in document.Paths.Values)
            foreach (var op in path.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>())
                foreach (var tag in op.Tags ?? new HashSet<OpenApiTagReference>())
                    if (tag.Name is { } n) used.Add(n);
        var tags = new HashSet<OpenApiTag>();
        foreach (var (name, description) in OpenApiEndpointCatalog.Modules)
            if (used.Contains(name)) tags.Add(new OpenApiTag { Name = name, Description = description });
        document.Tags = tags;
    }

    private static void EnsureComponents(OpenApiDocument document)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[CookieScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Cookie,
            Name = "Medora.Auth",
            Description = "ASP.NET Core Identity authentication cookie (HttpOnly, Secure, SameSite=Strict, 8-hour sliding expiry). " +
                          "Set by POST /api/auth/login and sent automatically by the browser. It cannot be entered through the Authorize button.",
        };
        document.Components.SecuritySchemes[XsrfScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Header,
            Name = "X-XSRF-TOKEN",
            Description = "Antiforgery token, required on every POST/PUT/PATCH/DELETE under /api (also anonymous ones such as login). " +
                          "Value = the XSRF-TOKEN cookie issued by GET /api/auth/antiforgery, login and logout. " +
                          "Swagger UI and Angular add it automatically; it must match the HttpOnly Medora.Antiforgery cookie.",
        };
    }

    // ---------- operations ----------

    private static async Task DescribeOperationAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        var description = context.Description;
        var method = description.HttpMethod?.ToUpperInvariant() ?? "GET";
        var relativePath = Regex.Replace(description.RelativePath ?? "", @":[^}]+", "").TrimEnd('/'); // "{id:int}" → "{id}"
        var key = $"{method} /{relativePath}";
        var document = context.Document;
        if (document is not null) EnsureComponents(document);

        var metadata = description.ActionDescriptor.EndpointMetadata;
        var anonymous = metadata.OfType<IAllowAnonymous>().Any();
        var roles = anonymous ? [] : RolesOf(metadata);
        var unsafeMethod = method is "POST" or "PUT" or "PATCH" or "DELETE";
        var rateLimited = metadata.OfType<EnableRateLimitingAttribute>().Any();

        if (!OpenApiEndpointCatalog.Entries.TryGetValue(key, out var doc))
        {
            operation.Summary = Undocumented;
            operation.Description = $"{Undocumented}: no catalog entry for '{key}'.";
            return;
        }

        operation.Summary = doc.Summary;
        operation.OperationId = OperationId(method, relativePath);
        var access = anonymous
            ? "**Authentication:** not required (anonymous)."
            : roles.Length == 0
                ? "**Authentication:** required (cookie `Medora.Auth`). **Allowed roles:** any signed-in user (Patient, Doctor or Admin)."
                : $"**Authentication:** required (cookie `Medora.Auth`). **Allowed roles:** {string.Join(", ", roles)}.";
        var lines = new List<string> { doc.Description, "", access };
        if (doc.Rules is { } rules) lines.Add($"**Rules:** {rules}");
        if (unsafeMethod) lines.Add("**Antiforgery:** header `X-XSRF-TOKEN` required (added automatically by Swagger UI and Angular).");
        if (rateLimited) lines.Add("**Rate limit:** limited per client IP (default 10 requests per minute); excess requests get 429.");
        operation.Description = string.Join("\n\n", lines);

        if (document is not null)
        {
            operation.Tags = new HashSet<OpenApiTagReference> { new(doc.Module, document) };
            document.Tags ??= new HashSet<OpenApiTag>();
            if (!document.Tags.Any(t => t.Name == doc.Module)) document.Tags.Add(new OpenApiTag { Name = doc.Module });

            var requirement = new OpenApiSecurityRequirement();
            if (!anonymous) requirement[new OpenApiSecuritySchemeReference(CookieScheme, document)] = [];
            if (unsafeMethod) requirement[new OpenApiSecuritySchemeReference(XsrfScheme, document)] = [];
            operation.Security = requirement.Count > 0 ? [requirement] : [];
        }

        foreach (var p in operation.Parameters ?? []) SimplifyNumbers(p.Schema);
        if (doc.Parameters is { } parameterDocs && operation.Parameters is { } parameters)
            foreach (var p in parameters.OfType<OpenApiParameter>())
                if (p.Name is { } name && parameterDocs.TryGetValue(name, out var text)) p.Description = text;

        if (doc.RequestExample is { } example && operation.RequestBody is OpenApiRequestBody body && body.Content is { } content)
            foreach (var media in content.Values.OfType<OpenApiMediaType>())
                media.Example = JsonNode.Parse(example);

        // Responses: replace the generic inferred "200 OK" with the documented ones, then add the standard cases.
        var all = new List<ApiResponseDoc>(doc.Responses);
        if (unsafeMethod) all.Add(new(400, "Missing or invalid antiforgery token (`code`: `antiforgery`), or malformed request.", typeof(ProblemDetails), "application/problem+json"));
        if (!anonymous) all.Add(new(401, "Not signed in, session expired, or the account was deactivated.", typeof(ProblemDetails), "application/problem+json"));
        if (roles.Length > 0) all.Add(new(403, $"Signed in but not in an allowed role ({string.Join(", ", roles)}).", typeof(ProblemDetails), "application/problem+json"));
        if (rateLimited) all.Add(new(429, "Too many requests from this client IP. Try again in a minute."));
        var responses = new OpenApiResponses();
        foreach (var r in all)
        {
            var code = r.Status.ToString();
            if (responses.TryGetValue(code, out var existing))
            {
                // Same status for more than one reason (e.g. 400 validation + 400 antiforgery): keep the first schema, merge the text.
                if (existing is OpenApiResponse merged && !string.IsNullOrEmpty(r.Description)) merged.Description += " Or: " + r.Description;
                continue;
            }
            responses[code] = await ResponseAsync(r, context, ct);
        }
        operation.Responses = responses;
    }

    private static async Task<IOpenApiResponse> ResponseAsync(ApiResponseDoc r, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        var response = new OpenApiResponse { Description = r.Description };
        if (r.Type is null) return response;
        response.Content = new Dictionary<string, OpenApiMediaType> { [r.ContentType] = new() { Schema = await SchemaAsync(r.Type, context, ct) } };
        return response;
    }

    private static async Task<IOpenApiSchema> SchemaAsync(Type type, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        if (type == typeof(string)) return new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" };
        if (type.IsArray)
            return new OpenApiSchema { Type = JsonSchemaType.Array, Items = await SchemaAsync(type.GetElementType()!, context, ct) };
        var schema = await context.GetOrCreateSchemaAsync(type, null, ct);
        if (context.Document is not { } document) return schema;
        // Registered as a reusable component so the same DTO is not repeated inline in every response.
        document.Components!.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        if (!document.Components.Schemas.ContainsKey(type.Name)) document.AddComponent(type.Name, schema);
        return new OpenApiSchemaReference(type.Name, document);
    }

    private static string[] RolesOf(IList<object> metadata)
    {
        var roles = new List<string>();
        foreach (var data in metadata.OfType<IAuthorizeData>())
        {
            if (data.Policy is { } policy && PolicyRoles.TryGetValue(policy, out var r)) roles.AddRange(r);
            if (!string.IsNullOrWhiteSpace(data.Roles)) roles.AddRange(data.Roles.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        }
        foreach (var policy in metadata.OfType<AuthorizationPolicy>())
            roles.AddRange(policy.Requirements.OfType<RolesAuthorizationRequirement>().SelectMany(x => x.AllowedRoles));
        string[] order = [Roles.Patient, Roles.Doctor, Roles.Admin];
        return roles.Distinct().OrderBy(r => Array.IndexOf(order, r)).ToArray();
    }

    private static string OperationId(string method, string relativePath)
    {
        var parts = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Skip(1) // skip "api"
            .Select(s => s.Trim('{', '}').Replace(".", "-"))
            .SelectMany(s => s.Split('-'))
            .Select(s => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..]);
        return method.ToLowerInvariant() + string.Concat(parts);
    }
}
