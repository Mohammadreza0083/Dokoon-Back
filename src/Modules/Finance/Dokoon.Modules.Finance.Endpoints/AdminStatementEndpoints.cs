using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Finance.Application;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Finance.Endpoints;

internal static class AdminStatementEndpoints
{
    internal sealed record FreezeInput(Guid CityId, string? Reason, string? Password);
    internal sealed record CourierFreezeInput(bool? IsFleet, Guid CityId, DateOnly? PeriodStart, string? Reason, string? Password);
    internal sealed record PayoutInput(string? Reason, string? Password);
    internal sealed record CopyInput(string? Field);

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/admin/restaurant-debts", async (Guid? cityId, string? level, string? q, int? page, int? pageSize,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListRestaurantDebtsQuery(AccessClaims.UserIdOf(user), cityId, level, q,
                page ?? 1, pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(FinanceAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-finance")
            .Produces<RestaurantDebtPage>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        var group = v1.MapGroup("/admin/settlements")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(FinanceAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-finance")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("", async (Guid? cityId, string? kind, string? status, string? q, int? page, int? pageSize,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListFrozenStatementsQuery(AccessClaims.UserIdOf(user), cityId, kind, status, q,
                page ?? 1, pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<FrozenStatementPage>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/restaurants/{restaurantId:guid}/finalize", async (Guid restaurantId, FreezeInput body,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new FreezeRestaurantStatementCommand(AccessClaims.UserIdOf(user), restaurantId, body.CityId,
                body.Reason, body.Password), ct)).ToHttpResult(TypedResults.Ok))
            .RequireIdempotencyKey()
            .Produces<FrozenStatementDto>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/couriers/{beneficiaryId:guid}/finalize", async (Guid beneficiaryId, CourierFreezeInput body,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new FreezeCourierStatementCommand(AccessClaims.UserIdOf(user), beneficiaryId, body.IsFleet,
                body.CityId, body.PeriodStart, body.Reason, body.Password), ct)).ToHttpResult(TypedResults.Ok))
            .RequireIdempotencyKey()
            .Produces<FrozenStatementDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/{id:guid}/copy", async (Guid id, CopyInput body, ClaimsPrincipal user, ISender sender, HttpResponse response,
                CancellationToken ct) =>
            {
                response.Headers.CacheControl = "no-store";
                return (await sender.Send(new CopySettlementFieldCommand(AccessClaims.UserIdOf(user), id, body.Field), ct))
                    .ToHttpResult(TypedResults.Ok);
            })
            .RequireIdempotencyKeyWithoutStoring()
            .Produces<SettlementCopyDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPost("/{id:guid}/payout", async (Guid id, PayoutInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ConfirmFrozenStatementPaidCommand(AccessClaims.UserIdOf(user), id, body.Reason, body.Password),
                ct)).ToHttpResult(TypedResults.Ok))
            .RequireIdempotencyKey()
            .Produces<FrozenStatementDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }
}
