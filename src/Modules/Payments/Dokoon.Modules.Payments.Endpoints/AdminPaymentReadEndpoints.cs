using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.Modules.Payments.Application.Payments;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Payments.Endpoints;

internal static class AdminPaymentReadEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin/payments")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(GatewayAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("payments")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("", async (Guid? cityId, string? view, string? mismatch, string? q, int? page, int? pageSize,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new AdminPaymentFilter(AccessClaims.UserIdOf(user), cityId, view, mismatch, q,
                page ?? 1, pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminPaymentPage>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new AdminPaymentDetailQuery(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminPaymentRow>()
            .ProducesProblem(StatusCodes.Status404NotFound);
    }
}
