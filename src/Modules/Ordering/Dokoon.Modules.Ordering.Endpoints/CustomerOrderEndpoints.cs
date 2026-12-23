using System.Security.Claims;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Ordering.Application.Checkout;
using Dokoon.Modules.Ordering.Application.CustomerOrders;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Ordering.Endpoints;

internal sealed record NoCourierChoiceInput(string? Choice);
internal sealed record CancelOrderInput(string ReasonId, string? Text = null);
internal sealed record RateOrderInput(int RestaurantStars, int? CourierStars = null, string? Text = null);
internal sealed record ReportOrderInput(string TypeId, string Text, IReadOnlyList<Guid>? PhotoUploadIds = null);

/// <summary>B-34. Every route is for the owning customer only; someone else's order is always 404.</summary>
internal static class CustomerOrderEndpoints
{
    private const string Tag = "orders";

    public static void Map(IEndpointRouteBuilder v1)
    {
        var orders = v1.MapGroup("/orders")
            .RequireAuthorization(AuthorizationPolicies.Customer)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags(Tag);

        orders.MapGet("", async (string? tab, string? cursor, int? limit, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListCustomerOrdersQuery(AccessClaims.UserIdOf(user), tab ?? "active",
                        new PageRequest(cursor, limit ?? 20)), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("The customer's orders, active or past")
            .Produces<CustomerOrderPageDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        orders.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetCustomerOrderQuery(AccessClaims.UserIdOf(user), id), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("One order of the customer")
            .Produces<CustomerOrderDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        orders.MapPost("/{id:guid}/no-courier-choice", async (Guid id, NoCourierChoiceInput input,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ChooseNoCourier(id, AccessClaims.UserIdOf(user), input.Choice), ct)).ToHttpResult(TypedResults.Ok))
            .RequireIdempotencyKey()
            .WithSummary("Act on the order after the courier search fails")
            .Produces<CustomerOrderDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        orders.MapPost("/{id:guid}/cancel", async (Guid id, CancelOrderInput body, ClaimsPrincipal user, ISender sender,
                    CancellationToken ct)
                => (await sender.Send(new CancelOrderCommand(id, AccessClaims.UserIdOf(user), body.ReasonId, body.Text), ct))
                    .ToHttpResult(change => TypedResults.Ok(change.ToDto())))
            .AcceptIdempotencyKey()
            .WithSummary("Cancel an order before the restaurant answers")
            .Produces<CustomerOrderChangeDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        orders.MapPost("/{id:guid}/report", async (Guid id, ReportOrderInput body, ClaimsPrincipal user, ISender sender,
                    CancellationToken ct)
                => (await sender.Send(new ReportOrderCommand(id, AccessClaims.UserIdOf(user), body.TypeId, body.Text,
                        body.PhotoUploadIds ?? []), ct))
                    .ToHttpResult(reportId => TypedResults.Created($"/v1/orders/{id}/report", new { id = reportId })))
            .WithSummary("Report a problem with an order")
            .Produces(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        orders.MapPost("/{id:guid}/rating", async (Guid id, RateOrderInput body, ClaimsPrincipal user, ISender sender,
                    CancellationToken ct)
                => (await sender.Send(new RateOrderCommand(id, AccessClaims.UserIdOf(user), body.RestaurantStars,
                        body.CourierStars, body.Text), ct))
                    .ToHttpResult(ratingId => TypedResults.Created($"/v1/orders/{id}/rating", new { id = ratingId })))
            .WithSummary("Rate a delivered order once")
            .Produces(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        orders.MapPost("/{id:guid}/payment/retry", async (Guid id, ClaimsPrincipal user, ISender sender,
                    CancellationToken ct)
                => (await sender.Send(new RetryPaymentCommand(id, AccessClaims.UserIdOf(user)), ct))
                    .ToHttpResult(TypedResults.Ok))
            .AcceptIdempotencyKey()
            .WithSummary("Retry the online payment of a pending order")
            .Produces<PaymentInitDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        orders.MapGet("/{id:guid}/reorder", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ReorderQuery(AccessClaims.UserIdOf(user), id), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("The old lines priced with today's menu")
            .Produces<QuoteDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }
}
