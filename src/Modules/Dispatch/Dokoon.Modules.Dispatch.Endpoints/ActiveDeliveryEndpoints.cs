using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Dispatch.Application.Active;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Dispatch.Endpoints;

internal static class ActiveDeliveryEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        ArgumentNullException.ThrowIfNull(v1);
        var orders = v1.MapGroup("/c/orders")
            .RequireAuthorization(AuthorizationPolicies.Courier)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("courier");

        orders.MapGet("/active", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new GetActiveOrderQuery(), ct)).ToHttpResult(ActiveOrNoContent))
            .AddEndpointFilter(DoNotCache)
            .WithSummary("Get the assigned order")
            .WithDescription("Includes the pickup and drop-off contact details while the order is assigned.")
            .Produces<ActiveOrderDto>()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        DescribeMutation(orders.MapPost("/{id:guid}/stage", async (Guid id, StageBody body, ISender sender, CancellationToken ct)
                => (await sender.Send(new AdvanceStageCommand(id, body.Stage, body.CheckedItems), ct)).ToHttpResult(TypedResults.Ok))
            .AddEndpointFilter(DoNotCache)
            .AcceptIdempotencyKey(context => ReplayActiveOrder(context, new GetActiveOrderQuery { OrderId = context.GetArgument<Guid>(0) })))
            .WithSummary("Advance to the next delivery stage")
            .WithDescription("Example: {\"stage\":\"pickup\"}. Advancing to toCust requires every order line in checkedItems.")
            .Produces<ActiveOrderDto>();

        DescribeMutation(orders.MapPost("/{id:guid}/withdraw", async (Guid id, ReasonBody body, ISender sender, CancellationToken ct)
                => (await sender.Send(new WithdrawCommand(id, body.Reason), ct)).ToHttpResult(TypedResults.NoContent))
            .AcceptIdempotencyKey())
            .WithSummary("Withdraw before picking up the order")
            .WithDescription("Example: {\"reason\":\"Courier breakdown\"}.")
            .Produces(StatusCodes.Status204NoContent);

        DescribeMutation(orders.MapPost("/{id:guid}/issue", async (Guid id, ReasonBody body, ISender sender, CancellationToken ct)
                => (await sender.Send(new ReportIssueCommand(id, body.Reason), ct)).ToHttpResult(TypedResults.NoContent))
            .AcceptIdempotencyKey())
            .WithSummary("Report a delivery issue")
            .WithDescription("Example: {\"reason\":\"Restaurant closed\"}.")
            .Produces(StatusCodes.Status204NoContent);

        DescribeMutation(orders.MapPost("/{id:guid}/unreachable", async (Guid id, ISender sender, CancellationToken ct)
                => (await sender.Send(new ReportUnreachableCommand(id), ct)).ToHttpResult(TypedResults.NoContent))
            .AcceptIdempotencyKey())
            .WithSummary("Report that the customer is unreachable")
            .WithDescription("Available after pickup. Repeated reports within two minutes are acknowledged once.")
            .Produces(StatusCodes.Status204NoContent);

        DescribeMutation(orders.MapPost("/{id:guid}/deliver", async (Guid id, [FromBody] DeliverBody? body, ISender sender, CancellationToken ct)
                => (await sender.Send(new DeliverCommand(id, body?.CashCollected), ct)).ToHttpResult(TypedResults.Ok))
            .AcceptIdempotencyKey())
            .WithSummary("Complete delivery and record any cash collected")
            .WithDescription("For a cash order submit the amount received, for example {\"cashCollected\":52000}.")
            .Produces<DeliverResultDto>();
    }

    internal static async ValueTask<object?> ReplayActiveOrder(EndpointFilterInvocationContext context, GetActiveOrderQuery query)
    {
        var sender = context.HttpContext.RequestServices.GetRequiredService<ISender>();
        var active = await sender.Send(query, context.HttpContext.RequestAborted);
        return active.ToHttpResult(order => order is null ? CommonErrors.NotFound.ToProblem() : TypedResults.Ok(order));
    }

    internal static ValueTask<object?> DoNotCache(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        return next(context);
    }

    private static IResult ActiveOrNoContent(ActiveOrderDto? order)
        => order is null ? TypedResults.NoContent() : TypedResults.Ok(order);

    private static RouteHandlerBuilder DescribeMutation(RouteHandlerBuilder endpoint)
        => endpoint.WithMetadata(new NativeClientCsrfAttribute())
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private sealed record StageBody(string Stage, IReadOnlyList<Guid>? CheckedItems);
    private sealed record ReasonBody(string Reason);
    private sealed record DeliverBody(long? CashCollected);
}
