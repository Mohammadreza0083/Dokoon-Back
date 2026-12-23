using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Catalog.Application.Admin;
using Dokoon.Modules.Catalog.Application.Photos;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Catalog.Endpoints;

internal static class AdminDishPhotoEndpoints
{
    internal sealed record PhotoDecisionInput(string? Decision, string? Reason);

    public static void Map(IEndpointRouteBuilder v1)
    {
        var photos = v1.MapGroup("/admin/dish-photos")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(CatalogPermissions.PhotosReview))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-partners")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        photos.MapGet("", async (Guid? cityId, string? status, int? page, int? pageSize, ClaimsPrincipal user,
                ISender sender, CancellationToken ct)
            => (await sender.Send(new ListAdminDishPhotosQuery(AccessClaims.UserIdOf(user), cityId, status ?? "PENDING",
                page ?? 1, pageSize ?? 20), ct)).ToHttpResult(TypedResults.Ok))
            .Produces<AdminDishPhotoPage>();

        photos.MapPost("/{id}/decision", async (string id, PhotoDecisionInput body, ClaimsPrincipal user,
                ISender sender, CancellationToken ct)
            => (await sender.Send(new DecideAdminDishPhotoCommand(AccessClaims.UserIdOf(user), id, body.Decision, body.Reason), ct))
                .ToHttpResult(TypedResults.Ok))
            .AcceptIdempotencyKey()
            .Produces<AdminDishPhoto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}
