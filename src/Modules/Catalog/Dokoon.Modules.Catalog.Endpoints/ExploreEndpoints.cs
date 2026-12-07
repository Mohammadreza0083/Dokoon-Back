using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Catalog.Application.Discovery;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Catalog.Endpoints;

internal static class ExploreEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var catalog = v1.MapGroup("").WithTags("discovery").RequireRateLimiting(RateLimitPolicies.Public);
        catalog.MapGet("/home", async (Guid? cityId, double? lat, double? lng, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new HomeQuery(cityId, lat, lng, OptionalCustomer(user)), ct)).ToHttpResult(TypedResults.Ok))
            .AllowAnonymous().AddEndpointFilter(PrivateResponse).WithSummary("Browse public restaurant sections and cuisines").Produces<HomeDto>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).ProducesProblem(StatusCodes.Status429TooManyRequests);

        catalog.MapGet("/search", async (string? q, double? lat, double? lng, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SearchCatalogQuery(q, lat, lng, OptionalCustomer(user)), ct)).ToHttpResult(TypedResults.Ok))
            .AllowAnonymous().AddEndpointFilter(PrivateResponse).WithSummary("Search public restaurants and foods").Produces<SearchDto>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity).ProducesProblem(StatusCodes.Status429TooManyRequests);

        catalog.MapGet("/search/suggestions", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SearchSuggestionsQuery(OptionalCustomer(user)), ct)).ToHttpResult(TypedResults.Ok))
            .AllowAnonymous().WithSummary("Read popular searches and the customer's own search history").Produces<SearchSuggestionsDto>()
            .ProducesProblem(StatusCodes.Status429TooManyRequests).AddEndpointFilter(PrivateResponse);
    }

    internal static Guid? OptionalCustomer(ClaimsPrincipal user)
    {
        var id = AccessClaims.UserIdOf(user);
        return id != Guid.Empty && user.HasClaim(AuthorizationPolicies.AudienceClaim, AuthorizationPolicies.Customer) ? id : null;
    }

    internal static ValueTask<object?> PrivateResponse(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "private, no-store";
        return next(context);
    }
}
