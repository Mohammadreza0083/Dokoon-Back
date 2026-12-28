using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.Modules.Payments.Application.Payments;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Payments.Endpoints;

internal static class AdminPaymentActionEndpoints
{
    private static readonly IReadOnlyDictionary<string, int> ValidationStatuses = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
    };

    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(GatewayAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("payments")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapPost("/payments/{id:guid}/inquiry", async (Guid id,
                [FromHeader(Name = IdempotencyEndpointFilter.HeaderName)] Guid key, HttpContext http, ISender sender, CancellationToken ct)
            => (await sender.Send(new InquireAdminPayment(AccessClaims.UserIdOf(http.User), id, key, Ip(http)), ct))
                .ToHttpResult(TypedResults.Ok, ValidationStatuses))
            .Produces<AdminInquiryResult>();

        group.MapPost("/payments/{id:guid}/refunds", (Guid id,
                [FromHeader(Name = IdempotencyEndpointFilter.HeaderName)] Guid key, AdminRefundForm input, HttpContext http,
                ISender sender, CancellationToken ct) => RefundAsync(id, false, key, input, http, sender, ct))
            .Produces<AdminRefundResult>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status423Locked);

        group.MapPost("/orders/{id:guid}/refunds", (Guid id,
                [FromHeader(Name = IdempotencyEndpointFilter.HeaderName)] Guid key, AdminRefundForm input, HttpContext http,
                ISender sender, CancellationToken ct) => RefundAsync(id, true, key, input, http, sender, ct))
            .Produces<AdminRefundResult>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status423Locked);
    }

    private static async Task<IResult> RefundAsync(Guid id, bool byOrder, Guid key, AdminRefundForm input, HttpContext http,
        ISender sender, CancellationToken ct)
        => (await sender.Send(new RequestAdminRefund(AccessClaims.UserIdOf(http.User), id, byOrder, key, input, Ip(http)), ct))
            .ToHttpResult(result => TypedResults.Created((string?)null, result), ValidationStatuses);

    private static string? Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString();
}
