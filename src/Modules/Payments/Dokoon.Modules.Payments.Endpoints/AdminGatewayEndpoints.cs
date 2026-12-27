using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Payments.Application.Gateways;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Payments.Endpoints;

internal static class AdminGatewayEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin/payments/gateways")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(GatewayAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General);
        group.MapGet("", List);
        group.MapPost("", Add);
        group.MapPatch("/{id:guid}", Update);
        group.MapDelete("/{id:guid}", Delete);
    }

    private static async Task<IResult> List(ClaimsPrincipal user, ISender sender, CancellationToken ct)
        => (await sender.Send(new ListGatewaysQuery(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(Results.Ok);

    private static async Task<IResult> Add(AddGatewayBody body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
        => (await sender.Send(new AddGatewayCommand(AccessClaims.UserIdOf(user), body.Kind, body.Priority), ct))
            .ToHttpResult(gateway => Results.Created($"/v1/admin/payments/gateways/{gateway.Id}", gateway));

    private static async Task<IResult> Update(Guid id, UpdateGatewayBody body, ClaimsPrincipal user, ISender sender,
            CancellationToken ct)
        => (await sender.Send(new UpdateGatewayCommand(AccessClaims.UserIdOf(user), id, body.Enabled, body.Priority), ct))
            .ToHttpResult(Results.Ok);

    private static async Task<IResult> Delete(Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
        => (await sender.Send(new DeleteGatewayCommand(AccessClaims.UserIdOf(user), id), ct))
            .ToHttpResult(_ => Results.NoContent());
}
