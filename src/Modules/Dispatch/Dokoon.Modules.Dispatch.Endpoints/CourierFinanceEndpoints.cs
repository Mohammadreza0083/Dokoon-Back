using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Dispatch.Application.Finance;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Dispatch.Endpoints;

internal static class CourierFinanceEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/c")
            .RequireAuthorization(AuthorizationPolicies.Courier)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("courier-finance")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/earnings", async (string? period, ISender sender, CancellationToken ct)
                => (await sender.Send(new CourierEarningsQuery(period), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("The signed-in courier's earnings and cash balance")
            .Produces<CourierEarningsDto>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/settlements", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new CourierSettlementsQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .WithSummary("The signed-in courier's latest payouts, one per settlement period")
            .ExemptFromPaging("The latest 52 recorded settlements are returned.")
            .Produces<IReadOnlyList<CourierSettlementDto>>();
    }
}
