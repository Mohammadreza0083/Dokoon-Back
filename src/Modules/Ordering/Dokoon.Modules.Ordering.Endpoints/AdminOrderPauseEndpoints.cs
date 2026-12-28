using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Ordering.Application.Admin;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Ordering.Endpoints;

internal static class AdminOrderPauseEndpoints
{
    private static readonly IReadOnlyDictionary<string, int> ValidationStatus =
        new Dictionary<string, int>(StringComparer.Ordinal) { ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest };

    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin/settings/order-pauses")
            .RequireAuthorization(AuthorizationPolicies.Admin)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("settings")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListAdminOrderPauses(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(PermissionPolicies.For(AdminOrderPermissions.Read))
            .WithSummary("Read the configured order pauses visible to this administrator")
            .ExemptFromPaging("The city directory is returned as one settings list.")
            .Produces<CityOrderPauseList>();

        // The pause revision commits the request key with its audit record. Auth and confirmation run on every retry.
        group.MapPut("/{cityId:guid}", async (Guid cityId, [FromHeader(Name = IdempotencyEndpointFilter.HeaderName)] Guid key,
                AdminOrderPauseInput input, HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new SaveAdminOrderPause(AccessClaims.UserIdOf(http.User), cityId, key, input,
                http.Connection.RemoteIpAddress?.ToString()), ct)).ToHttpResult(TypedResults.Ok, ValidationStatus))
            .RequireAuthorization(PermissionPolicies.For(AdminOrderPermissions.Manage))
            .WithSummary("Pause or resume the acceptance of new orders in a city")
            .Produces<CityOrderPauseDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);
    }

}
