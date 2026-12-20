using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Dispatch.Application.Active;
using Dokoon.Modules.Dispatch.Application.Offers;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Dispatch.Endpoints;

internal static class OfferEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        ArgumentNullException.ThrowIfNull(v1);
        var couriers = v1.MapGroup("/c").RequireAuthorization(AuthorizationPolicies.Courier).WithTags("courier");

        couriers.MapGet("/offers", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new ListOffersQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithSummary("Pending offers of the courier")
            .WithDescription("Live offers only, soonest expiry first: restaurant, areas, distances, minutes, earnings. Never customer contact data.")
            .Produces<IReadOnlyList<OfferDto>>()
            .ExemptFromPaging("Courier contract array, limited to Dispatch:WaveSize offers per request.")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        couriers.MapPost("/offers/{id:guid}/accept", async (Guid id, ISender sender, CancellationToken ct)
                => (await sender.Send(new AcceptOfferCommand(id), ct)).ToHttpResult(TypedResults.Ok))
            .AddEndpointFilter(ActiveDeliveryEndpoints.DoNotCache)
            .AcceptIdempotencyKey(context => ActiveDeliveryEndpoints.ReplayActiveOrder(context,
                new GetActiveOrderQuery { OfferId = context.GetArgument<Guid>(0) }))
            .WithMetadata(new NativeClientCsrfAttribute())
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithSummary("Accept an offer")
            .WithDescription("The first accept wins. A taken, expired or foreign offer answers 409 OFFER_UNAVAILABLE; a courier who already has an order 409 ALREADY_BUSY; a suspended one 403 COURIER_NOT_ALLOWED.")
            .Produces<ActiveOrderDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        couriers.MapPost("/offers/{id:guid}/reject", async (Guid id, ISender sender, CancellationToken ct)
                => (await sender.Send(new RejectOfferCommand(id), ct)).ToHttpResult(() => TypedResults.NoContent()))
            .WithMetadata(new NativeClientCsrfAttribute())
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithSummary("Reject an offer")
            .WithDescription("Idempotent: an unknown or already answered offer is 204; another courier's offer is 404.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
