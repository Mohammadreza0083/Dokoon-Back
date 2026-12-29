using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Dokoon.BuildingBlocks.Web.Security;

public static class AuthorizationPolicies
{
    public const string Admin = "admin";

    /// <summary>Signed in to the customer app.</summary>
    public const string Customer = "customer";

    /// <summary>
    /// Signed in to the customer app, or a guest who sends no credential at all. A dead session is not a guest:
    /// it gets 401, so the client renews it instead of silently losing the customer's own answer.
    /// </summary>
    public const string CustomerOrGuest = "customer-or-guest";

    /// <summary>Signed in to the restaurant app or panel.</summary>
    public const string Restaurant = "restaurant";

    /// <summary>Signed in to the courier app.</summary>
    public const string Courier = "courier";

    /// <summary>Signed in to the fleet panel (/f).</summary>
    public const string FleetManager = "fleet-manager";

    /// <summary>The claim the Identity module (E1) will issue for a session's audience.</summary>
    public const string AudienceClaim = "audience";

    /// <summary>Deny by default: anything not marked otherwise needs a signed-in caller.</summary>
    public static void Configure(AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        foreach (var audience in new[] { Admin, Customer, Restaurant, Courier, FleetManager })
        {
            options.AddPolicy(audience, p => p.RequireAuthenticatedUser().RequireClaim(AudienceClaim, audience));
        }

        options.AddPolicy(CustomerOrGuest, p => p.RequireAssertion(context =>
            context.User.Identity?.IsAuthenticated == true
                ? context.User.HasClaim(AudienceClaim, Customer)
                : context.Resource is HttpContext http && !SessionCookie.HasCredential(http.Request)));
    }
}
