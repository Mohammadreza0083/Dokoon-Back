using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Payments.Application.Gateways;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Payments.Endpoints;

internal static class BrowserGatewayEndpoints
{
    private static readonly IReadOnlyDictionary<string, int> ValidationStatuses = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
        ["GATEWAY_CREDENTIALS_ENV_MANAGED"] = StatusCodes.Status400BadRequest,
        ["GATEWAY_KIND_UNKNOWN"] = StatusCodes.Status400BadRequest,
        ["GATEWAY_NOT_CONFIGURED"] = StatusCodes.Status400BadRequest,
    };

    public static void Map(IEndpointRouteBuilder v1)
    {
        var gateways = v1.MapGroup("/admin/gateways")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(GatewayAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("finance")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        gateways.MapGet("", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListBrowserGateways(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok))
            .ExemptFromPaging("A bounded directory of the registered payment plugins.")
            .Produces<BrowserGatewayList>();

        gateways.MapPost("", async ([FromHeader(Name = IdempotencyEndpointFilter.HeaderName)] Guid key,
                BrowserGatewayForm input, HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new SaveBrowserGateway(AccessClaims.UserIdOf(http.User), null, key, input,
                http.Connection.RemoteIpAddress?.ToString()), ct))
                .ToHttpResult(gateway => TypedResults.Created($"/v1/admin/gateways/{gateway.Id}", gateway), ValidationStatuses))
            .Produces<BrowserGateway>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);

        gateways.MapPut("/{id:guid}", async (Guid id, [FromHeader(Name = IdempotencyEndpointFilter.HeaderName)] Guid key,
                BrowserGatewayForm input, HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new SaveBrowserGateway(AccessClaims.UserIdOf(http.User), id, key, input,
                http.Connection.RemoteIpAddress?.ToString()), ct)).ToHttpResult(TypedResults.Ok, ValidationStatuses))
            .Produces<BrowserGateway>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status423Locked);

        BrowserGatewayActionEndpoints.Map(gateways);
    }
}
