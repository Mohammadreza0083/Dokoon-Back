using System.Net;
using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Web;
using Dokoon.BuildingBlocks.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.Tests.Security;

public sealed class AuthorizationGuardRailTests
{
    [Fact]
    public async Task Endpoints_without_explicit_anonymous_are_denied_by_default()
    {
        using var f = new DokoonApiFactory("Production");
        (await f.Https().GetAsync("/v1/__test/protected", TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public void Every_admin_route_requires_admin_policy(string environment)
    {
        using var f = new DokoonApiFactory(environment);
        _ = f.CreateClient();
        var endpoints = f.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();

        // Only credential and refresh entry points may run before access-token authentication.
        string[] signIn =
        [
            "v1/admin/auth/otp/request", "v1/admin/auth/verify", "v1/admin/auth/password",
            "v1/admin/auth/login", "v1/admin/auth/otp/verify", "v1/admin/auth/otp/resend", "v1/admin/auth/refresh",
        ];
        var routes = endpoints.ToArray();
        foreach (var path in signIn)
        {
            routes.ShouldContain(e => e.RoutePattern.RawText!.TrimStart('/') == path && e.Metadata.GetMetadata<IAllowAnonymous>() != null, path);
        }

        var admin = routes.Where(e => (e.RoutePattern.RawText!.TrimStart('/').StartsWith("v1/admin")
                                       || e.RoutePattern.RawText!.TrimStart('/').StartsWith("admin"))
                                      && !signIn.Contains(e.RoutePattern.RawText!.TrimStart('/'))).ToArray();
        foreach (var e in admin)
        {
            e.Metadata.GetMetadata<IAllowAnonymous>().ShouldBeNull(e.RoutePattern.RawText);
            e.Metadata.GetOrderedMetadata<IAuthorizeData>().ShouldContain(a => a.Policy == AuthorizationPolicies.Admin, e.RoutePattern.RawText);
        }
    }

    [Fact]
    public void Production_api_docs_require_admin_policy()
    {
        using var f = new DokoonApiFactory("Production");
        _ = f.CreateClient();
        var docs = f.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.Contains("openapi") || e.RoutePattern.RawText!.Contains("scalar")).ToArray();
        docs.ShouldNotBeEmpty();
        docs.ShouldAllBe(e => e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy == AuthorizationPolicies.Admin));
    }
}
