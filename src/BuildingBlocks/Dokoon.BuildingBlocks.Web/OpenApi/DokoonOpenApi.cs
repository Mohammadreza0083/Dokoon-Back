using Dokoon.BuildingBlocks.Web.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace Dokoon.BuildingBlocks.Web.OpenApi;

public static class DokoonOpenApi
{
    public const string Document = "v1";
    private const string BasePath = "/v1";

    public static IServiceCollection AddDokoonOpenApi(this IServiceCollection services)
        => services.AddOpenApi(Document, options => options.AddDocumentTransformer((document, _, _) =>
        {
            document.Info.Title = "Loghme Chi API";
            // Matches the contracts: the version lives in the server URL, not in each path.
            document.Servers = [new OpenApiServer { Url = BasePath }];
            var paths = new OpenApiPaths();
            foreach (var (path, item) in document.Paths)
            {
                paths.Add(path.StartsWith(BasePath + "/", StringComparison.Ordinal) ? path[BasePath.Length..] : path, item);
            }

            document.Paths = paths;
            document.AddComponent("Error", ErrorSchema());
            document.Components!.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>(StringComparer.Ordinal);
            document.Components.SecuritySchemes["bearerAuth"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
            };
            document.Components.SecuritySchemes["cookieAuth"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Cookie,
                Name = SessionCookie.CustomerName,
                Description = "Restaurant and courier endpoints read their own session cookies.",
            };
            return Task.CompletedTask;
        }));

    /// <summary>OpenAPI JSON and the Scalar UI: open in Development, admin only everywhere else.</summary>
    public static void MapDokoonApiDocs(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var document = app.MapOpenApi();
        var ui = app.MapScalarApiReference(o => o
            .DisableDefaultFonts()
            .DisableTelemetry()
            .DisableAgent()
            .DisableMcp());

        if (app.Environment.IsDevelopment())
        {
            document.AllowAnonymous();
            ui.AllowAnonymous();
        }
        else
        {
            document.RequireAuthorization(AuthorizationPolicies.Admin);
            ui.RequireAuthorization(AuthorizationPolicies.Admin);
        }
    }

    /// <summary>Declares the error responses every non-trivial endpoint can return.</summary>
    public static RouteHandlerBuilder WithStandardErrors(this RouteHandlerBuilder builder)
        => builder
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status500InternalServerError);

    private static OpenApiSchema ErrorSchema() => new()
    {
        Type = JsonSchemaType.Object,
        Required = new HashSet<string>(StringComparer.Ordinal) { "code", "message" },
        Properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
        {
            ["code"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "Machine-readable code, e.g. NOT_FOUND" },
            ["message"] = new OpenApiSchema { Type = JsonSchemaType.String, Description = "English diagnostic text. Clients localize by code." },
            ["details"] = new OpenApiSchema { Type = JsonSchemaType.Object },
        },
    };
}
