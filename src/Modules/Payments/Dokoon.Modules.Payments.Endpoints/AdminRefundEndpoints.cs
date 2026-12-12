using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.Modules.Payments.Application.Refunds;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Payments.Endpoints;

internal static class AdminRefundEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin/payments/refunds")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(GatewayAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General);
        group.MapGet("", List);
        group.MapPost("/{id:guid}/complete", Complete);
    }

    private static async Task<IResult> List(string? status, string? cursor, ClaimsPrincipal user, ISender sender, CancellationToken ct)
        => (await sender.Send(new ListRefundsQuery(status, cursor, AccessClaims.UserIdOf(user)), ct))
            .ToHttpResult(Results.Ok);

    private static async Task<IResult> Complete(Guid id, CompleteRefundBody body, ClaimsPrincipal user, ISender sender,
        CancellationToken ct)
        => (await sender.Send(new CompleteRefundCommand(id, body.BankReference, AccessClaims.UserIdOf(user)), ct))
            .ToHttpResult(Results.Ok);
}
