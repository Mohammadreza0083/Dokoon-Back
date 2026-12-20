using System.Collections.ObjectModel;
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

/// <summary>Public review reads and signed-in customer submissions.</summary>
public static class FoodReviewEndpoints
{
    private static readonly ReadOnlyDictionary<string, int> ValidationStatuses = new(
        new Dictionary<string, int> { ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest });

    /// <summary>Maps the food review routes under the versioned API.</summary>
    public static void Map(IEndpointRouteBuilder v1)
    {
        var reviews = v1.MapGroup("/foods/{id:guid}/reviews").WithTags("discovery");
        reviews.MapGet("", async (Guid id, string? cursor, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetFoodReviewsQuery(id, cursor), ct)).ToHttpResult(TypedResults.Ok, ValidationStatuses))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Public)
            .WithSummary("List published reviews for a food, newest first")
            .WithDescription("Repeat the request with the returned nextCursor to continue. Distribution lists counts for 5 through 1 stars.")
            .Produces<ReviewPageDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        reviews.MapPost("", async (Guid id, SubmitReviewBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SubmitReviewCommand(AccessClaims.UserIdOf(user), id, body.Stars, body.Text), ct))
                    .ToHttpResult(() => TypedResults.StatusCode(StatusCodes.Status201Created), ValidationStatuses))
            .RequireAuthorization(AuthorizationPolicies.Customer)
            .RequireRateLimiting(RateLimitPolicies.Review)
            .AcceptIdempotencyKey()
            .WithSummary("Submit a review for a recently delivered food")
            .WithDescription("""A signed-in customer can submit one review per food. Example: {"stars":5,"text":"Arrived hot."}""")
            .Produces(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private sealed record SubmitReviewBody(int Stars, string? Text);
}
