using System.Security.Claims;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Ordering.Endpoints;

internal sealed record AcceptOrderInput(int PrepMinutes);
internal sealed record ExtendOrderInput(int AddMinutes);
internal sealed record RejectOrderInput(string ReasonId);
internal sealed record ReadyOrderInput(string? Courier);
internal sealed record DeliverRestaurantOrderInput(long? CashCollected);

/// <summary>
/// B-35. The restaurant id always comes from the signed-in manager, never from the client; every
/// action accepts an Idempotency-Key because the panel retries.
/// </summary>
internal static class RestaurantOrderEndpoints
{
    private const string Path = "/r/orders";
    private const string Tag = "restaurant-orders";

    public static void Map(IEndpointRouteBuilder v1)
    {
        var orders = v1.MapGroup(Path)
            .RequireAuthorization(AuthorizationPolicies.Restaurant)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags(Tag);

        orders.MapGet("", async (string? tab, string? cursor, int? limit, DateOnly? from, DateOnly? to,
                    ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListRestaurantOrdersQuery(AccessClaims.UserIdOf(user), tab ?? "new",
                        new PageRequest(cursor, limit ?? 20), from, to), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("The restaurant's orders by tab")
            .Produces<RestaurantOrderPageDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        orders.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetRestaurantOrderQuery(AccessClaims.UserIdOf(user), id), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("One order of the restaurant")
            .Produces<RestaurantOrderDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        orders.MapPost("/{id:guid}/accept", async (Guid id, AcceptOrderInput body, ClaimsPrincipal user, ISender sender,
                    CancellationToken ct)
                => (await sender.Send(new AcceptOrderCommand(id, AccessClaims.UserIdOf(user), body.PrepMinutes), ct))
                    .ToHttpResult(accepted => TypedResults.Ok(RestaurantOrderActionDto.From(accepted))))
            .AcceptIdempotencyKey()
            .WithSummary("Accept an order with preparation minutes")
            .Produces<RestaurantOrderActionDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        orders.MapPost("/{id:guid}/extend", async (Guid id, ExtendOrderInput body, ClaimsPrincipal user, ISender sender,
                    CancellationToken ct)
                => (await sender.Send(new ExtendOrderCommand(id, AccessClaims.UserIdOf(user), body.AddMinutes), ct))
                    .ToHttpResult(extended => TypedResults.Ok(RestaurantOrderActionDto.From(extended))))
            .AcceptIdempotencyKey()
            .WithSummary("Add minutes to the preparation time")
            .Produces<RestaurantOrderActionDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        orders.MapPost("/{id:guid}/reject", async (Guid id, RejectOrderInput body, ClaimsPrincipal user, ISender sender,
                    CancellationToken ct)
                => (await sender.Send(new RejectOrderCommand(id, AccessClaims.UserIdOf(user), body.ReasonId), ct))
                    .ToHttpResult(rejected => TypedResults.Ok(RestaurantOrderActionDto.From(rejected))))
            .AcceptIdempotencyKey()
            .WithSummary("Reject a new order with a reason")
            .Produces<RestaurantOrderActionDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        orders.MapPost("/{id:guid}/cancel", async (Guid id, RejectOrderInput body, ClaimsPrincipal user, ISender sender,
                    CancellationToken ct)
                => (await sender.Send(new CancelPreparingOrderCommand(id, AccessClaims.UserIdOf(user), body.ReasonId), ct))
                    .ToHttpResult(canceled => TypedResults.Ok(RestaurantOrderActionDto.From(canceled))))
            .AcceptIdempotencyKey()
            .WithSummary("Cancel an order that is already preparing")
            .Produces<RestaurantOrderActionDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        orders.MapPost("/{id:guid}/ready", async (Guid id, ReadyOrderInput? body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new MarkReadyOrderCommand(id, AccessClaims.UserIdOf(user), body?.Courier), ct))
                    .ToHttpResult(ready => TypedResults.Ok(RestaurantOrderActionDto.From(ready))))
            .AcceptIdempotencyKey()
            .WithSummary("Mark a preparing order ready")
            .Produces<RestaurantOrderActionDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // TDD skeleton (E7)
        orders.MapPost("/{id:guid}/delivered", async (Guid id, DeliverRestaurantOrderInput body, ClaimsPrincipal user,
                ISender sender, CancellationToken ct)
                => (await sender.Send(new DeliverRestaurantOrderCommand(id, AccessClaims.UserIdOf(user), body.CashCollected), ct))
                    .ToHttpResult(order => TypedResults.Ok(order)))
            .AcceptIdempotencyKey()
            .WithSummary("Mark a restaurant courier delivery complete")
            .Produces<RestaurantOrderDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        orders.MapPost("/{id:guid}/handover", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new HandOverOrderCommand(id, AccessClaims.UserIdOf(user)), ct))
                    .ToHttpResult(handedOver => TypedResults.Ok(RestaurantOrderActionDto.From(handedOver))))
            .AcceptIdempotencyKey()
            .WithSummary("Hand a ready order over for delivery")
            .Produces<RestaurantOrderActionDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
