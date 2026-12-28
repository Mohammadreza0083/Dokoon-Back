using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Promotions.Application.Admin;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Promotions.Endpoints;

internal static class AdminDiscountEndpoints
{
    internal sealed record StatusInput(bool? Enabled);

    public static void Map(IEndpointRouteBuilder v1)
    {
        var codes = v1.MapGroup("/admin/discount-codes")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(DiscountAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-marketing")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        codes.MapGet("", async (Guid? cityId, string? kind, string? q, int? page, int? pageSize, ClaimsPrincipal user,
                ISender sender, CancellationToken ct)
            => (await sender.Send(new ListAdminDiscountsQuery(AccessClaims.UserIdOf(user), cityId, kind, q, page ?? 1,
                pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminDiscountPage>();

        codes.MapPost("", async (AdminDiscountInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new CreateAdminDiscountCommand(AccessClaims.UserIdOf(user), body), ct))
                .ToHttpResult(created => TypedResults.Created($"/v1/admin/discount-codes/{created.Id}", created)))
            .AcceptIdempotencyKey()
            .Produces<AdminDiscountCode>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status409Conflict);

        codes.MapPost("/preview", async (PreviewDiscountInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new PreviewAdminDiscountQuery(AccessClaims.UserIdOf(user), body), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<DiscountPreview>();

        codes.MapPost("/{id:guid}/status", async (Guid id, StatusInput body, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new SetAdminDiscountStatusCommand(AccessClaims.UserIdOf(user), id, body.Enabled), ct))
                .ToHttpResult(TypedResults.Ok))
            .AcceptIdempotencyKey()
            .Produces<AdminDiscountCode>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        codes.MapGet("/{id:guid}/usage", async (Guid id, int? page, int? pageSize, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListDiscountUsageQuery(AccessClaims.UserIdOf(user), id, page ?? 1, pageSize ?? 20), ct))
                .ToHttpResult(TypedResults.Ok))
            .WithSummary("Read the scoped orders that used a discount code")
            .Produces<PromoOrderUsagePage>().ProducesProblem(StatusCodes.Status404NotFound);
    }
}
