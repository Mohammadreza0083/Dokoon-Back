using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.Tests.Security;

/// <summary>
/// E3 T6: deny by default means every anonymous route is a decision. A new AllowAnonymous fails this test until
/// it is added here, in review, with its reason.
/// </summary>
public sealed class AnonymousAllowListTests
{
    private static readonly Dictionary<string, string> Allowed = new(StringComparer.Ordinal)
    {
        ["* /health/live"] = "liveness probe",
        ["* /health/ready"] = "readiness probe",
        ["* {*path}"] = "fallback 404 for unknown routes",
        ["GET /scalar/scalar.js"] = "API docs UI library file; the document itself needs the admin policy in Production",
        ["GET /scalar/scalar.aspnetcore.js"] = "API docs UI library file",
        ["GET /scalar/favicon.svg"] = "API docs UI icon",
        ["GET /v1/cities"] = "public city list before sign-in",
        ["GET /v1/restaurants"] = "public restaurant discovery before sign-in",
        ["GET /v1/restaurants/{id:guid}"] = "public restaurant details before sign-in",
        ["GET /v1/restaurants/{id:guid}/menu"] = "public restaurant menu before sign-in",
        ["GET /v1/foods/{id:guid}"] = "public food details before sign-in",
        ["GET /v1/foods/{id:guid}/reviews/"] = "public published food reviews before sign-in",
        ["GET /v1/home"] = "public home before sign-in",
        ["GET /v1/campaigns"] = "active campaign discovery before sign-in",
        ["GET /v1/campaigns/{id:guid}"] = "active campaign details before sign-in",
        ["GET /v1/search"] = "public catalog search before sign-in",
        ["GET /v1/search/suggestions"] = "public search suggestions before sign-in",
        ["GET /v1/app/config"] = "app start-up configuration",
        ["GET /v1/content/{key}"] = "public static pages",
        ["GET /v1/r/terms"] = "public partner terms before restaurant registration",
        ["POST /v1/partner-requests"] = "rate-limited partner application before sign-in",
        ["POST /v1/checkout/quote"] = "guest cart price; reads the public menu only, and a dead session still gets 401",
        ["GET /v1/support/info"] = "support contact before sign-in",
        ["GET /v1/r/stream"] = "ticket-authenticated WebSocket",
        ["GET /v1/payments/callback/{provider}"] = "payment gateway return; verified server-side with the gateway before any state change",
        ["POST /v1/auth/otp/request"] = "customer sign-in step 1",
        ["POST /v1/auth/otp/verify"] = "customer sign-in step 2",
        ["POST /v1/auth/refresh"] = "token refresh (the refresh token is the credential)",
        ["POST /v1/r/auth/otp/request"] = "restaurant sign-in step 1",
        ["POST /v1/r/auth/otp/verify"] = "restaurant sign-in step 2",
        ["POST /v1/r/auth/refresh"] = "token refresh",
        ["POST /v1/c/auth/otp"] = "courier sign-in step 1",
        ["POST /v1/c/auth/verify"] = "courier sign-in step 2",
        ["POST /v1/c/auth/refresh"] = "cookie refresh (CSRF-checked)",
        ["POST /v1/f/auth/otp/request"] = "fleet manager sign-in step 1",
        ["POST /v1/f/auth/otp/verify"] = "fleet manager sign-in step 2",
        ["POST /v1/f/auth/refresh"] = "token refresh",
        ["POST /v1/admin/auth/otp/request"] = "admin sign-in step 1",
        ["POST /v1/admin/auth/verify"] = "admin sign-in step 2 (code and password)",
        ["POST /v1/admin/auth/password"] = "first admin password with the one-time setup token",
        ["POST /v1/admin/auth/login"] = "browser admin sign-in starts with a valid password",
        ["POST /v1/admin/auth/otp/verify"] = "browser admin sign-in requires the issued SMS challenge and its code",
        ["POST /v1/admin/auth/otp/resend"] = "browser admin resend requires a current challenge from the password step",
        ["POST /v1/admin/auth/refresh"] = "browser admin refresh requires the refresh cookie and CSRF proof",
    };

    private static string Describe(RouteEndpoint e)
    {
        var methods = e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
        return $"{(methods is { Count: > 0 } ? string.Join(',', methods) : "*")} {e.RoutePattern.RawText}";
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public void Every_anonymous_route_is_on_the_allow_list(string environment)
    {
        using var f = new DokoonApiFactory(environment);
        _ = f.CreateClient();

        var anonymous = f.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null
                || e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == AuthorizationPolicies.CustomerOrGuest))
            .Select(Describe)
            .Where(d => !d.Contains("/__test/", StringComparison.Ordinal))
            .ToList();

        // API docs are anonymous only outside Production (see DokoonOpenApi); everything else must be listed.
        var unexpected = anonymous.Where(d => !Allowed.ContainsKey(d) && !(environment != "Production" && d.Contains("/openapi", StringComparison.Ordinal)) && !(environment != "Production" && d.Contains("/scalar", StringComparison.Ordinal))).ToList();
        unexpected.ShouldBeEmpty();

        // A stale entry is as bad as a missing one: the list must describe the running app.
        if (environment == "Production")
        {
            Allowed.Keys.Where(k => !anonymous.Contains(k)).ShouldBeEmpty();
        }
    }
}
