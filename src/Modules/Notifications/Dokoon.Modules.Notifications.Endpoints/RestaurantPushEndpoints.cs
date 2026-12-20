using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Notifications.Application.PushSubscriptions;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Notifications.Endpoints;

internal sealed record RestaurantPushInput(string Provider, string Token);

/// <summary>Registers push subscriptions for the signed-in restaurant.</summary>
public static class RestaurantPushEndpoints
{
    /// <summary>Maps the restaurant push subscription endpoint.</summary>
    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapPost("/r/push/subscribe", async (RestaurantPushInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SubscribeRestaurantPushCommand(Guid.Empty, AccessClaims.UserIdOf(user),
                    body.Provider, body.Token), ct)).ToHttpResult(TypedResults.NoContent, NotificationHttp.ValidationStatus))
            .RequireAuthorization(AuthorizationPolicies.Restaurant)
            .RequireRateLimiting(RateLimitPolicies.RegisterDevice)
            .WithTags("support")
            .WithSummary("Register a restaurant push subscription")
            .WithDescription("Send provider fcm with a device token, or provider webpush with a serialized PushSubscription.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
