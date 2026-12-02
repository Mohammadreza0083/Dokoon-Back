using Microsoft.AspNetCore.Authorization;

namespace Dokoon.BuildingBlocks.Web.Security;

public static class AuthorizationPolicies
{
    public const string Admin = "admin";

    /// <summary>Signed in to the customer app (B-17 registers the policy).</summary>
    public const string Customer = "customer";

    /// <summary>Signed in to the restaurant app or panel (B-17 registers the policy).</summary>
    public const string Restaurant = "restaurant";

    /// <summary>Signed in to the courier app (B-17 registers the policy).</summary>
    public const string Courier = "courier";

    /// <summary>The claim the Identity module (E1) will issue for a session's audience.</summary>
    public const string AudienceClaim = "audience";

    /// <summary>Deny by default: anything not marked otherwise needs a signed-in caller.</summary>
    public static void Configure(AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        options.AddPolicy(Admin, p => p.RequireAuthenticatedUser().RequireClaim(AudienceClaim, Admin));
    }
}
