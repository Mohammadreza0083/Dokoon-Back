using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Dispatch.Application.History;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Dispatch.Endpoints;

/// <summary>B-40. The courier's own finished deliveries; the caller id always comes from the session.</summary>
internal static class CourierHistoryEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/c/orders/history", async (string? cursor, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new CourierHistoryQuery(AccessClaims.UserIdOf(user), cursor), ct))
                    .ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Courier)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("courier-history")
            .WithSummary("The courier's finished deliveries, newest first")
            .Produces<CourierHistoryPage>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }
}
