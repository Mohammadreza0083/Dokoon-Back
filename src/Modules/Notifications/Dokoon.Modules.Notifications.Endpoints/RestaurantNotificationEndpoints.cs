using System.Security.Claims;
using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Notifications.Application.Inbox;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Notifications.Endpoints;

internal sealed class ReadRestaurantNotificationsInput
{
    [JsonIgnore]
    public bool IdsSpecified { get; private set; }

    public IReadOnlyList<Guid>? Ids
    {
        get;
        init
        {
            field = value;
            IdsSpecified = true;
        }
    }
}

/// <summary>The restaurant manager's notification inbox.</summary>
public static class RestaurantNotificationEndpoints
{
    /// <summary>Maps inbox listing and read operations.</summary>
    public static void Map(IEndpointRouteBuilder v1)
    {
        var inbox = v1.MapGroup("/r/notifications")
            .RequireAuthorization(AuthorizationPolicies.Restaurant)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("support");

        inbox.MapGet("", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListRestaurantNotificationsQuery(AccessClaims.UserIdOf(user)), ct))
                    .ToHttpResult(TypedResults.Ok, NotificationHttp.ValidationStatus))
            .WithSummary("List the signed-in manager's restaurant notifications")
            .WithDescription("Returns the restaurant's last 50 notifications, newest first.")
            .ExemptFromPaging("The restaurant inbox returns at most the 50 newest notifications.")
            .Produces<IReadOnlyList<RestaurantNotificationDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        inbox.MapPost("/read", async (ReadRestaurantNotificationsInput? body, ClaimsPrincipal user, ISender sender,
                    CancellationToken ct)
                => (await sender.Send(new MarkRestaurantNotificationsReadCommand(AccessClaims.UserIdOf(user), body?.Ids,
                        body?.IdsSpecified ?? false), ct))
                    .ToHttpResult(TypedResults.NoContent, NotificationHttp.ValidationStatus))
            .WithSummary("Mark restaurant notifications as read")
            .WithDescription("Send up to 100 ids, or send {} to mark all of the restaurant's notifications as read.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
