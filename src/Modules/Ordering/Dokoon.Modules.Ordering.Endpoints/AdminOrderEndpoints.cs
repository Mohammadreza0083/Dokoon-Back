using System.Security.Claims;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Ordering.Application.Admin;
using Dokoon.Modules.Ordering.Contracts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Ordering.Endpoints;

internal static class AdminOrderEndpoints
{
    private static readonly IReadOnlyDictionary<string, int> OrderLimitsStatuses =
        new Dictionary<string, int>(StringComparer.Ordinal) { ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest };

    internal sealed record AdminOrderListParameters(Guid? CityId, string? Q, string? Status, string? FulfillmentType,
        string? DeliveryProvider, Guid? RestaurantId, DateOnly? From, DateOnly? To, int? Page, int? PageSize);

    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin/orders")
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-orders")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("", async ([AsParameters] AdminOrderListParameters query, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListAdminOrders(AccessClaims.UserIdOf(user), new AdminOrderFilter(
                        query.CityId, query.Q, query.Status, query.FulfillmentType, query.DeliveryProvider,
                        query.RestaurantId, query.From, query.To, query.Page ?? 1, query.PageSize ?? 20)), ct))
                    .ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminOrderPermissions.Read))
            .WithSummary("Search and filter city-scoped orders")
            .Produces<AdminOrderPage>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/live", async (Guid? cityId, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListLiveAdminOrders(AccessClaims.UserIdOf(user), cityId), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminOrderPermissions.Read))
            .WithSummary("List orders requiring active monitoring")
            .Produces<AdminLiveOrders>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/live/stream", AdminOrderStreamEndpoint.StreamAsync)
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminOrderPermissions.Read))
            .WithSummary("Cookie-authenticated WebSocket of city-scoped live order changes")
            .ExcludeFromDescription();

        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetAdminOrder(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminOrderPermissions.Read))
            .WithSummary("Read an order timeline, payment, courier and call history")
            .Produces<AdminOrderDetail>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/cancel", async (Guid id, AdminOrderCancelInput input, ClaimsPrincipal user, ISender sender,
                CancellationToken ct)
                => (await sender.Send(new CancelAdminOrder(AccessClaims.UserIdOf(user), id, input), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminOrderPermissions.Manage))
            .RequireIdempotencyKey()
            .WithSummary("Cancel an order and request any applicable refund")
            .Produces<AdminOrderDetail>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPut("/{id:guid}/courier", async (Guid id, AdminOrderCourierInput input, ClaimsPrincipal user, ISender sender,
                CancellationToken ct)
                => (await sender.Send(new AssignAdminOrderCourier(AccessClaims.UserIdOf(user), id, input), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminOrderPermissions.Manage))
            .RequireIdempotencyKey()
            .WithSummary("Assign an eligible courier to a city-scoped Loghme Chi order")
            .Produces<AdminOrderDetail>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/{id:guid}/calls", async (Guid id, AdminOrderCallInput input, ClaimsPrincipal user, ISender sender,
                CancellationToken ct)
                => (await sender.Send(new AddAdminOrderCall(AccessClaims.UserIdOf(user), id, input), ct)).ToHttpResult(result => TypedResults.Created((string?)null, result)))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminOrderPermissions.Manage))
            .RequireIdempotencyKey()
            .WithSummary("Append an audited call note to a city-scoped order")
            .Produces<AdminOrderCallDto>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        var reports = v1.MapGroup("/admin/order-reports")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminOrderPermissions.ManageReports))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-orders")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        reports.MapGet("", async (string? cursor, int? limit, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListAdminOrderReports(AccessClaims.UserIdOf(user), cursor, limit ?? 20), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("List city-scoped order reports")
            .Produces<CursorPage<AdminOrderReport>>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        reports.MapPost("/{id:guid}/resolution", async (Guid id, AdminOrderCancelInput input,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ResolveAdminOrderReport(AccessClaims.UserIdOf(user), id, input), ct))
                    .ToHttpResult(TypedResults.NoContent))
            .RequireIdempotencyKey()
            .WithSummary("Resolve a city-scoped order report")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        v1.MapGet("/admin/settings/order-limits", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetAdminOrderLimits(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminOrderPermissions.Read))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-orders")
            .WithSummary("Read the stage thresholds for stuck orders")
            .Produces<OrderStuckLimits>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        v1.MapPut("/admin/settings/order-limits", async (AdminOrderLimitsInput input, HttpContext http, ISender sender, CancellationToken ct)
                => (await sender.Send(new SaveAdminOrderLimits(AccessClaims.UserIdOf(http.User), input,
                        http.Connection.RemoteIpAddress?.ToString()), ct)).ToHttpResult(TypedResults.Ok, OrderLimitsStatuses))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminOrderPermissions.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .RequireIdempotencyKey()
            .WithTags("admin-orders")
            .WithSummary("Change and audit the global stuck-order thresholds")
            .Produces<OrderStuckLimits>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        v1.MapGet("/admin/exports/orders", async (Guid? cityId, string? q,
                [FromQuery(Name = "filters[status]")] string? status,
                [FromQuery(Name = "filters[fulfillmentType]")] string? fulfillment,
                [FromQuery(Name = "filters[deliveryProvider]")] string? provider,
                [FromQuery(Name = "filters[restaurantId]")] Guid? restaurant,
                [FromQuery(Name = "filters[from]")] DateOnly? from,
                [FromQuery(Name = "filters[to]")] DateOnly? to,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ExportAdminOrders(AccessClaims.UserIdOf(user), new AdminOrderFilter(
                        cityId, q, status, fulfillment, provider, restaurant, from, to, 1, 20)), ct))
                    .ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminOrderPermissions.Read))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-orders")
            .WithSummary("Export filtered, city-scoped orders with masked customer phones")
            .Produces<AdminOrderExportTable>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
