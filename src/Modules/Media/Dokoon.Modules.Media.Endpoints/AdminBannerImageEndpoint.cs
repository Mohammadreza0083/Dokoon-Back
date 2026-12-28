using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Media.Application.UploadImage;
using Dokoon.Modules.Media.Contracts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Media.Endpoints;

internal static class AdminBannerImageEndpoint
{
    private const long BodyLimit = 2 * 1024 * 1024 + 64 * 1024;
    private static readonly IReadOnlyDictionary<string, int> ErrorStatuses = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
        ["UPLOAD_TYPE_NOT_ALLOWED"] = StatusCodes.Status400BadRequest,
        ["UPLOAD_INVALID_IMAGE"] = StatusCodes.Status400BadRequest,
        ["BANNER_IMAGE_RATIO"] = StatusCodes.Status400BadRequest,
        ["BANNER_IMAGE_TOO_LARGE"] = StatusCodes.Status413PayloadTooLarge,
    };

    public static void Map(IEndpointRouteBuilder v1)
        => v1.MapPost("/admin/uploads/banner-image", async (IFormFile file, ClaimsPrincipal user, ISender sender, CancellationToken ct) =>
        {
            await using var content = file.OpenReadStream();
            return (await sender.Send(new UploadBannerImage(AccessClaims.UserIdOf(user), content, file.Length), ct))
                .ToHttpResult(image => TypedResults.Created((string?)null, image), ErrorStatuses);
        })
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminBannerPermissions.Manage))
            .RequireRateLimiting(RateLimitPolicies.Upload)
            .RequireIdempotencyKey()
            .DisableAntiforgery()
            .WithMetadata(new AdminBannerMultipartCsrfAttribute(), new RequestSizeLimitAttribute(BodyLimit))
            .WithTags("admin-marketing")
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<UploadedBannerImage>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
}
