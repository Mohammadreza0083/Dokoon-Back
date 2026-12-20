using System.Security.Claims;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Promotions.Application.Promos;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Promotions.Endpoints;

internal static class PromoEndpoints
{
    internal static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/promos", async (Guid? cityId, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListPromosQuery(AccessClaims.UserIdOf(user), cityId), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Customer)
            .RequireRateLimiting(RateLimitPolicies.Promo)
            .WithTags("discovery")
            .WithSummary("List available public offers for the signed-in customer")
            .WithDescription("Optionally filter by cityId. Each offer includes a redeemable code such as WELCOME and its expiration.")
            .ExemptFromPaging($"Contract array limited to {PageRequestValidator.MaxLimit} eligible public offers.")
            .Produces<IReadOnlyList<PromoDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
