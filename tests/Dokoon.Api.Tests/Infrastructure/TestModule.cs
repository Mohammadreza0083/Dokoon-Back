using Dokoon.BuildingBlocks.Web;
using Dokoon.BuildingBlocks.Web.Security;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Api.Tests.Infrastructure;

/// <summary>Test-only endpoints, mounted under /v1/__test through the same IModule path as real modules.</summary>
internal sealed class TestModule : IModule
{
    public string Name => "Test";
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment) { }

    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        var g = v1.MapGroup("/__test");
        g.MapGet("/ok", () => Results.Ok(new { ok = true })).AllowAnonymous();
        g.MapGet("/throw", IResult () => throw new InvalidOperationException("boom-internal-detail")).AllowAnonymous();
        g.MapPost("/echo", (EchoBody body) => Results.Ok(body)).AllowAnonymous();
        g.MapGet("/protected", () => Results.Ok()); // no AllowAnonymous: deny-by-default must apply
        g.MapGet("/log-phone", (ILogger<TestModule> log) => { log.LogInformation("Login attempt for {Phone}", "09123456789"); return Results.Ok(); }).AllowAnonymous();
        g.MapPost("/state", () => Results.Ok()).AllowAnonymous();
        g.MapGet("/csrf", (IAntiforgery antiforgery, HttpContext context) => Results.Ok(new { token = antiforgery.GetAndStoreTokens(context).RequestToken })).AllowAnonymous();
        g.MapGet("/whoami", (System.Security.Claims.ClaimsPrincipal user) => Results.Ok(new
        {
            sub = user.FindFirst("sub")?.Value,
            audience = user.FindFirst(AuthorizationPolicies.AudienceClaim)?.Value,
            sid = user.FindFirst("sid")?.Value,
        }));
        g.MapGet("/admin-only", () => Results.Ok()).RequireAuthorization(AuthorizationPolicies.Admin);
        g.MapGet("/restaurant-only", () => Results.Ok()).RequireAuthorization(AuthorizationPolicies.Restaurant);
        g.MapGet("/otp", () => Results.Ok()).RequireRateLimiting(RateLimitPolicies.Otp).AllowAnonymous();
    }
}

public sealed record EchoBody(string Name);
