using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Ordering.Application.Checkout;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Ordering.Endpoints;

/// <summary>B-32. Thin: bind the draft, send one query, map the result.</summary>
internal static class CheckoutEndpoints
{
    private const string Tag = "checkout";

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapPost("/checkout/quote", async (CheckoutDraft draft, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new QuoteCheckoutQuery(AccessClaims.UserIdOf(user), draft), ct))
                    .ToHttpResult(quote => TypedResults.Ok(quote.ToDto())))
            .RequireAuthorization(AuthorizationPolicies.CustomerOrGuest)
            .RequireRateLimiting(RateLimitPolicies.Public)
            .WithTags(Tag)
            .WithSummary("Price a cart against the live menu")
            .WithDescription("Server prices always win; clientUnitPrice is ignored here. minOrder is always 0. fulfillment defaults to delivery; pickup skips the address and zone check, charges no delivery fee and always allows cash. A guest (no session at all) needs no addressId: deliveryFee is left out when it depends on the address, promo codes are not evaluated and there is no quoteId.")
            .Produces<QuoteDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
