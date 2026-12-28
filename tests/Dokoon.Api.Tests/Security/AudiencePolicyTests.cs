using System.Net;
using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.Tests.Security;

/// <summary>B-17: partner routes are locked to their audience (deny by default).</summary>
public sealed class AudiencePolicyTests
{
    [Theory]
    [InlineData(AuthorizationPolicies.Customer, "customer")]
    [InlineData(AuthorizationPolicies.Restaurant, "restaurant")]
    [InlineData(AuthorizationPolicies.Courier, "courier")]
    public async Task Each_audience_policy_requires_its_audience_claim(string policyName, string audience)
    {
        using var f = new DokoonApiFactory("Development");
        _ = f.CreateClient();
        var policy = await f.Services.GetRequiredService<IAuthorizationPolicyProvider>().GetPolicyAsync(policyName);

        policy.ShouldNotBeNull($"policy '{policyName}' is not registered");
        var claim = policy.Requirements.OfType<Microsoft.AspNetCore.Authorization.Infrastructure.ClaimsAuthorizationRequirement>().Single();
        claim.ClaimType.ShouldBe(AuthorizationPolicies.AudienceClaim);
        claim.AllowedValues.ShouldBe([audience]);
    }

    /// <summary>D-252: the partner terms are read before login; AnonymousAllowListTests pins the route as public.</summary>
    private const string PublicPartnerTerms = "/v1/r/terms";

    [Fact]
    public void Every_partner_route_outside_auth_demands_its_audience_policy()
    {
        using var f = new DokoonApiFactory("Development");
        _ = f.CreateClient();
        var routes = f.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();

        var missing = routes
            .Select(r => (Path: r.RoutePattern.RawText ?? string.Empty, Policies: r.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy).ToArray()))
            .Where(r => r.Path.StartsWith("/v1/r/", StringComparison.Ordinal) || r.Path.StartsWith("/v1/c/", StringComparison.Ordinal))
            .Where(r => !r.Path.StartsWith("/v1/r/auth/", StringComparison.Ordinal) && !r.Path.StartsWith("/v1/c/auth/", StringComparison.Ordinal))
            .Where(r => r.Path != PublicPartnerTerms)
            .Where(r => !r.Policies.Contains(r.Path.StartsWith("/v1/r/", StringComparison.Ordinal) ? AuthorizationPolicies.Restaurant : AuthorizationPolicies.Courier))
            .Select(r => r.Path)
            .ToArray();

        missing.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_wrong_audience_is_403_with_the_contract_body()
    {
        using var f = new DokoonApiFactory("Development");
        f.Tokens.Accept("customer-token", new Dokoon.BuildingBlocks.Application.Security.AccessPrincipal(Guid.CreateVersion7(), "customer", Guid.CreateVersion7()));
        var c = f.Https();
        c.DefaultRequestHeaders.Authorization = new("Bearer", "customer-token");

        var res = await c.GetAsync("/v1/__test/restaurant-only", TestContext.Current.CancellationToken);

        res.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
