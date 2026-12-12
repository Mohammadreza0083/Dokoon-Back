using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Web.Security;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.Tests.Security;

/// <summary>
/// The owner's design: Android apps (courier app) use Bearer; web clients, including the courier PWA,
/// use the __Host- session cookie plus CSRF. The native exemption therefore belongs to /v1/c/ only.
/// </summary>
public sealed class NativeClientCsrfGuardTests
{
    [Fact]
    public void Only_courier_app_routes_may_be_marked_native()
    {
        using var f = new DokoonApiFactory("Production");
        _ = f.CreateClient();
        var routes = f.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToArray();
        var native = routes.Where(e => e.Metadata.GetMetadata<NativeClientCsrfAttribute>() is not null).ToArray();

        native.ShouldNotBeEmpty();
        foreach (var endpoint in native)
        {
            var path = endpoint.RoutePattern.RawText!.TrimStart('/');
            path.ShouldStartWith("v1/c/");
            // Refresh and logout run on the refresh cookie before a user is known: never the native path.
            path.ShouldNotEndWith("/auth/refresh");
            path.ShouldNotEndWith("/auth/logout");
        }
    }
}
