using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Notifications.Application.Broadcasts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Notifications.Endpoints;

internal static class AdminBroadcastEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin/notification-broadcasts")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(BroadcastPermissions.Send))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-broadcasts")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("", async (BroadcastInput input, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new QueueBroadcast(AccessClaims.UserIdOf(user), input), ct))
                    .ToHttpResult(job => TypedResults.Accepted((string?)null, job)))
            .RequireIdempotencyKey()
            .WithSummary("Queue an authorized notification broadcast")
            .Produces<BroadcastJob>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetBroadcast(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("Read the delivery counts of a city-scoped broadcast")
            .Produces<BroadcastJob>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }
}
