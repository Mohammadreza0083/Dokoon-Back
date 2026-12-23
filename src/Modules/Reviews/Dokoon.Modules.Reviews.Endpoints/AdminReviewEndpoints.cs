using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Reviews.Application;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Reviews.Endpoints;

internal static class AdminReviewEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For("reviews.manage"))
            .RequireRateLimiting(RateLimitPolicies.General);
        group.MapGet("/reviews", async (ClaimsPrincipal user, ISender sender, string? status, string? cursor, int? limit, CancellationToken ct)
            => (await sender.Send(new ReviewQueueQuery(AccessClaims.UserIdOf(user), status, limit ?? 20, cursor), ct)).ToHttpResult(Results.Ok));
        group.MapPost("/reviews/{id:guid}/decision", async (Guid id, DecisionBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new DecideReview(AccessClaims.UserIdOf(user), id, body.Decision, body.Reason), ct)).ToHttpResult(Results.NoContent))
            .RequireIdempotencyKey();
        group.MapGet("/settings/review-moderation", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ReadModeration(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(Results.Ok));
        group.MapPut("/settings/review-moderation", async (ModerationDto body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SetModeration(AccessClaims.UserIdOf(user), body), ct)).ToHttpResult(Results.Ok))
            .RequireIdempotencyKey();
    }

    private sealed record DecisionBody(string Decision, string Reason);
}
