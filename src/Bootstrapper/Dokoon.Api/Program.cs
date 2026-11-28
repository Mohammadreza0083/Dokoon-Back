using Dokoon.Api.Health;
using Dokoon.Api.Options;
using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Web;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Observability;
using Dokoon.BuildingBlocks.Web.OpenApi;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Authentication;

if (args is [HealthProbe.Argument])
{
    return await HealthProbe.RunAsync();
}

var builder = WebApplication.CreateBuilder(args);

// Real modules are listed here, one line each.
IModule[] modules = [];

builder.Services.AddProblemDetails(DokoonProblemDetails.Configure);
// Binding failures answer 400 through the status-code pages instead of throwing.
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
builder.Services.AddAuthentication(OpaqueTokenDefaults.Scheme)
    .AddScheme<AuthenticationSchemeOptions, OpaqueTokenAuthenticationHandler>(OpaqueTokenDefaults.Scheme, null);
builder.Services.AddAuthorization(AuthorizationPolicies.Configure);
builder.Services.AddDokoonOpenApi();
builder.Services.AddMediator(o => o.ServiceLifetime = ServiceLifetime.Scoped);
builder.Services.AddDokoonApplication();
builder.Services.AddDokoonSettings();
builder.Services.AddDokoonSerilog();
builder.Services.AddDokoonHealthChecks();

foreach (var module in modules)
{
    module.AddServices(builder.Services, builder.Configuration);
    builder.Services.AddSingleton(module);
}

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();
app.UseMiddleware<RequestLoggingMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

app.MapDokoonHealthChecks();
app.MapDokoonApiDocs();

var v1 = app.MapGroup("/v1");
foreach (var module in app.Services.GetServices<IModule>())
{
    module.MapEndpoints(v1);
}

// Without this, the fallback policy would answer 401 for routes that do not exist.
app.MapFallback("{*path}", () => CommonErrors.NotFound.ToProblem()).AllowAnonymous().ExcludeFromDescription();

// Not RunAsync: it disposes the host when start-up validation fails, which races with test hosts
// that are still reading app.Services and hides the real error. A failed start still ends the process.
await app.StartAsync();
await app.WaitForShutdownAsync();
await app.DisposeAsync();
return 0;

/// <summary>Entry point, public so the HTTP tests can host the application.</summary>
public partial class Program;
