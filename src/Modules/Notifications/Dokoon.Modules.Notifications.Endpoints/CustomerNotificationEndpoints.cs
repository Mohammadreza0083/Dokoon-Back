using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Notifications.Application.Inbox;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Notifications.Endpoints;

internal sealed record ReadCustomerNotificationsInput(IReadOnlyList<Guid>? Ids, bool All);

/// <summary>The signed-in customer's notification inbox.</summary>
public static class CustomerNotificationEndpoints
{
    /// <summary>Maps inbox listing and read operations.</summary>
    public static void Map(IEndpointRouteBuilder v1)
    {
        var inbox = v1.MapGroup("/notifications")
            .RequireAuthorization(AuthorizationPolicies.Customer)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("profile");

        inbox.MapGet("", async (string? cursor, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListNotificationsQuery(AccessClaims.UserIdOf(user), cursor), ct))
                    .ToHttpResult(TypedResults.Ok, NotificationHttp.ValidationStatus))
            .WithSummary("List the signed-in customer's notifications")
            .WithDescription("Returns up to 20 notifications, newest first. Pass nextCursor as cursor to retrieve the next page.")
            .Produces<NotificationPageDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        inbox.MapPost("/read", async (ReadCustomerNotificationsInput? body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new MarkNotificationsReadCommand(AccessClaims.UserIdOf(user), body?.Ids, body?.All ?? false), ct))
                    .ToHttpResult(TypedResults.NoContent, NotificationHttp.ValidationStatus))
            .WithSummary("Mark customer notifications as read")
            .WithDescription("Send up to 100 ids, or send {\"all\":true} to mark all of the customer's notifications as read.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}

internal static class NotificationHttp
{
    internal static readonly IReadOnlyDictionary<string, int> ValidationStatus = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
    };
}
