using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Ordering.Application.Checkout;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Ordering.Endpoints;

/// <summary>B-33. Thin: bind the draft, send one command, map the result.</summary>
internal static class OrderEndpoints
{
    private const string Tag = "orders";

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapPost("/orders", async (CheckoutDraft draft, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new PlaceOrderCommand(AccessClaims.UserIdOf(user), draft), ct))
                    .ToHttpResult(order => TypedResults.Created($"/v1/orders/{order.Id}",
                        new CreateOrderResultDto(order.ToDto(), order.Payment))))
            .RequireAuthorization(AuthorizationPolicies.Customer)
            .RequireRateLimiting(RateLimitPolicies.Checkout)
            .RequireIdempotencyKey()
            .WithTags(Tag)
            .WithSummary("Place an order")
            .WithDescription("Server prices win. An invalid promo code places the order without a discount. " +
                             "Fulfillment defaults to delivery. Pickup needs no address and carries no delivery fee. " +
                             "An online order answers 201 with payment null when no gateway could start; the client then retries the payment.")
            .Produces<CreateOrderResultDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }
}
