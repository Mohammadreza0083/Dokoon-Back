using System.Collections;
using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Web.Paging;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.Tests;

/// <summary>E3 T0, project rule: a GET route that answers a plain array is either paged or explicitly exempt.</summary>
public sealed class PagingGuardRailTests
{
    /// <summary>Routes whose contract returns a small or explicitly bounded array.</summary>
    private static readonly string[] KnownExempt = ["/v1/cities", "/v1/r/doc-types", "/v1/c/doc-types", "/v1/r/reject-reasons", "/v1/restaurants/{id:guid}/menu", "/v1/r/hours", "/v1/r/menu", "/v1/c/offers", "/v1/c/settlements", "/v1/promos", "/v1/campaigns"];

    private const string RestaurantNotificationsPath = "/v1/r/notifications";

    private static RouteEndpoint[] Routes()
    {
        using var f = new DokoonApiFactory("Development");
        _ = f.CreateClient();
        return f.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToArray();
    }

    private static bool ReturnsArray(RouteEndpoint e)
        => e.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>()
            .Any(m => m.StatusCode == StatusCodes.Status200OK && m.Type is { } t && t != typeof(string) && typeof(IEnumerable).IsAssignableFrom(t));

    private static bool IsGet(RouteEndpoint e)
        => e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains("GET") == true;

    [Fact]
    public void Every_get_route_returning_an_array_is_marked_exempt_with_a_reason()
    {
        var offenders = Routes()
            .Where(e => IsGet(e) && ReturnsArray(e))
            .Where(e => e.Metadata.GetMetadata<PagingExemption>() is not { Reason.Length: > 0 })
            .Select(e => e.RoutePattern.RawText)
            .ToArray();

        offenders.ShouldBeEmpty("return CursorPage<T>, or mark the route with ExemptFromPaging(reason)");
    }

    [Fact]
    public void Only_the_known_lists_are_exempt_from_paging()
    {
        var routes = Routes();
        var exempt = routes
            .Where(e => e.Metadata.GetMetadata<PagingExemption>() is not null)
            .Select(e => e.RoutePattern.RawText!.TrimEnd('/'))
            .ToArray();

        string[] expected = [.. KnownExempt, RestaurantNotificationsPath, "/v1/r/settlements", "/v1/support/reasons",
            "/v1/r/support/reasons", "/v1/c/support/reasons", "/v1/r/faq", "/v1/c/faq", "/v1/admin/cities", "/v1/admin/settings/order-pauses",
            "/v1/admin/city-settings", "/v1/admin/gateways"];
        exempt.ShouldBe(expected, ignoreOrder: true);

        var offers = routes.Single(e => IsGet(e) && e.RoutePattern.RawText == "/v1/c/offers");
        ReturnsArray(offers).ShouldBeTrue();

        var notifications = routes.Single(e => IsGet(e) && e.RoutePattern.RawText?.TrimEnd('/') == RestaurantNotificationsPath);
        ReturnsArray(notifications).ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_exemption_needs_a_reason(string reason)
    {
        var app = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder().Build();
        var route = Microsoft.AspNetCore.Builder.EndpointRouteBuilderExtensions.MapGet(app, "/x", () => Array.Empty<int>());

        Should.Throw<ArgumentException>(() => route.ExemptFromPaging(reason));
    }
}
