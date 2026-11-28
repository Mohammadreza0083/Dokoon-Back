using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Web;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;

var builder = WebApplication.CreateBuilder(args);

// Real modules are listed here, one line each.
IModule[] modules = [];

builder.Services.AddProblemDetails(DokoonProblemDetails.Configure);
// Binding failures answer 400 through the status-code pages instead of throwing.
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
builder.Services.AddAuthentication(OpaqueTokenDefaults.Scheme)
    .AddScheme<AuthenticationSchemeOptions, OpaqueTokenAuthenticationHandler>(OpaqueTokenDefaults.Scheme, null);
builder.Services.AddAuthorization(o =>
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddMediator(o => o.ServiceLifetime = ServiceLifetime.Scoped);
builder.Services.AddDokoonApplication();

foreach (var module in modules)
{
    module.AddServices(builder.Services, builder.Configuration);
    builder.Services.AddSingleton(module);
}

var app = builder.Build();

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

var v1 = app.MapGroup("/v1");
foreach (var module in app.Services.GetServices<IModule>())
{
    module.MapEndpoints(v1);
}

// Without this, the fallback policy would answer 401 for routes that do not exist.
app.MapFallback("{*path}", () => CommonErrors.NotFound.ToProblem()).AllowAnonymous();

app.Run();

/// <summary>Entry point, public so the HTTP tests can host the application.</summary>
public partial class Program;
