using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Payments.Application.Gateways;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Payments.Endpoints;

/// <summary>State changes of one gateway; the group carries the admin policy, the rate limit and the tag.</summary>
internal static class BrowserGatewayActionEndpoints
{
    private static readonly IReadOnlyDictionary<string, int> ValidationStatuses = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
    };

    public static void Map(RouteGroupBuilder gateways)
    {
        gateways.MapPost("/{id:guid}/test", async (Guid id, HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new TestBrowserGateway(AccessClaims.UserIdOf(http.User), id, AddressOf(http)), ct))
                .ToHttpResult(TypedResults.Ok, ValidationStatuses))
            .Produces<BrowserGatewayTestResult>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        Risky(gateways.MapPost("/{id:guid}/status", async (Guid id,
                [FromHeader(Name = IdempotencyEndpointFilter.HeaderName)] Guid key, BrowserGatewayStatusForm input,
                HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new ChangeBrowserGatewayStatus(AccessClaims.UserIdOf(http.User), id, key, input,
                AddressOf(http)), ct)).ToHttpResult(TypedResults.Ok, ValidationStatuses)))
            .Produces<BrowserGateway>();

        Risky(gateways.MapPost("/{id:guid}/default", async (Guid id,
                [FromHeader(Name = IdempotencyEndpointFilter.HeaderName)] Guid key, BrowserGatewayConfirm input,
                HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new MakeBrowserGatewayDefault(AccessClaims.UserIdOf(http.User), id, key, input,
                AddressOf(http)), ct)).ToHttpResult(TypedResults.Ok, ValidationStatuses)))
            .Produces<BrowserGateway>();

        Risky(gateways.MapPost("/{id:guid}/archive", async (Guid id,
                [FromHeader(Name = IdempotencyEndpointFilter.HeaderName)] Guid key, BrowserGatewayConfirm input,
                HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new ArchiveBrowserGateway(AccessClaims.UserIdOf(http.User), id, key, input,
                AddressOf(http)), ct)).ToHttpResult(_ => TypedResults.NoContent(), ValidationStatuses)))
            .Produces(StatusCodes.Status204NoContent);
    }

    private static string? AddressOf(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();

    private static RouteHandlerBuilder Risky(RouteHandlerBuilder endpoint) => endpoint
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status423Locked);
}
