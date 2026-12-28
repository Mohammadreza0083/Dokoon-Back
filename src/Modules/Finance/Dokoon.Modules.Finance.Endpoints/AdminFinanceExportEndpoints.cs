using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Finance.Application;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Finance.Endpoints;

internal static class AdminFinanceExportEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin/exports")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(FinanceAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-finance")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/commission", async (Guid? cityId,
                [FromQuery(Name = "filters[restaurantId]")] Guid? restaurantId,
                [FromQuery(Name = "filters[from]")] DateOnly? from,
                [FromQuery(Name = "filters[to]")] DateOnly? to,
                ClaimsPrincipal user, HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new ExportCommissionQuery(new GetCommissionReportQuery(
                AccessClaims.UserIdOf(user), cityId, restaurantId, from, to), http.Connection.RemoteIpAddress?.ToString()), ct))
                .ToHttpResult(TypedResults.Ok))
            .Produces<FinanceExportTable>();

        MapSettlements(group, "settlements-restaurant", restaurant: true);
        MapSettlements(group, "settlements-courier", restaurant: false);
    }

    private static void MapSettlements(RouteGroupBuilder group, string list, bool restaurant)
    {
        group.MapGet($"/{list}", async (Guid? cityId, string? q,
                [FromQuery(Name = "filters[status]")] string? status,
                ClaimsPrincipal user, HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new ExportSettlementsQuery(AccessClaims.UserIdOf(user), cityId, restaurant, status, q,
                http.Connection.RemoteIpAddress?.ToString()), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<FinanceExportTable>();
    }
}
