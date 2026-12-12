using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Dispatch.Application.Presence;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Dispatch.Endpoints;

internal sealed record SetCourierStatusInput(bool Online);
internal sealed record ReportLocationInput(double Lat, double Lng, DateTimeOffset? At);

/// <summary>
/// B-37. The courier always comes from the session, never from the body. The location heartbeat is
/// throttled per user; coordinates are never logged.
/// </summary>
internal static class CourierStatusEndpoints
{
    private const string Tag = "courier";

    public static void Map(IEndpointRouteBuilder v1)
    {
        var courier = v1.MapGroup("/c")
            .RequireAuthorization(AuthorizationPolicies.Courier)
            .WithTags(Tag);

        courier.MapPut("/status", async (SetCourierStatusInput body, ClaimsPrincipal user, ISender sender,
                    CancellationToken ct)
                => (await sender.Send(new SetCourierStatusCommand(body.Online, AccessClaims.UserIdOf(user)), ct))
                    .ToHttpResult(status => TypedResults.Ok(status)))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithMetadata(new NativeClientCsrfAttribute())
            .WithSummary("Go online or offline")
            .WithDescription(
                "Going online asks the courier directory first: a pending, suspended or fleet-inactive courier "
                + "answers 403. Going offline with an active job answers 409 ACTIVE_ORDER.")
            .Produces<CourierStatusDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        courier.MapPost("/location", async (ReportLocationInput body, ClaimsPrincipal user, ISender sender,
                    CancellationToken ct)
                => (await sender.Send(new ReportLocationCommand(body.Lat, body.Lng, body.At, AccessClaims.UserIdOf(user)), ct))
                    .ToHttpResult(() => TypedResults.NoContent()))
            .RequireRateLimiting(RateLimitPolicies.CourierLocation)
            .WithMetadata(new NativeClientCsrfAttribute())
            .WithSummary("Report the current location")
            .WithDescription(
                "lat/lng within WGS84 bounds; at is optional and may be at most 30 seconds ahead or 5 minutes old. "
                + "A report older than the stored one is ignored. Offline is accepted only with an active job, "
                + "otherwise 409 NOT_ONLINE. At most one report per 3 seconds.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
