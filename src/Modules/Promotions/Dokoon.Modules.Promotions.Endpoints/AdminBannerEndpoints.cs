using System.Security.Claims;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Promotions.Application.Admin;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Promotions.Endpoints;

internal static class AdminBannerEndpoints
{
    private static readonly IReadOnlyDictionary<string, int> ValidationStatuses = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["VALIDATION"] = StatusCodes.Status400BadRequest,
        ["VALIDATION_FAILED"] = StatusCodes.Status400BadRequest,
    };

    public static void Map(IEndpointRouteBuilder v1)
    {
        var group = v1.MapGroup("/admin")
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(AdminBannerPermissions.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-marketing")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        group.MapGet("/banner-destinations", async (Guid? cityId, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListAdminBannerDestinations(AccessClaims.UserIdOf(user), cityId), ct))
                .ToHttpResult(TypedResults.Ok, ValidationStatuses)).Produces<BannerTargets>();

        group.MapGet("/banners", async (Guid? cityId, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new ListAdminBanners(AccessClaims.UserIdOf(user), cityId), ct))
                .ToHttpResult(TypedResults.Ok, ValidationStatuses)).Produces<AdminBannerList>();

        group.MapPost("/banners", async (BannerInput input, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new SaveAdminBanner(AccessClaims.UserIdOf(user), null, input), ct))
                .ToHttpResult(row => TypedResults.Created($"/v1/admin/banners/{row.Id}", row), ValidationStatuses))
            .RequireIdempotencyKey(AuthorizeMutation)
            .Produces<AdminBanner>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest);

        group.MapPut("/banners/{id:guid}", async (Guid id, BannerInput input, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new SaveAdminBanner(AccessClaims.UserIdOf(user), id, input), ct))
                .ToHttpResult(TypedResults.Ok, ValidationStatuses))
            .RequireIdempotencyKey(AuthorizeMutation)
            .Produces<AdminBanner>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapPost("/banners/{id:guid}/status", async (Guid id, BannerStatusInput input, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new SetAdminBannerStatus(AccessClaims.UserIdOf(user), id, input.Enabled), ct))
                .ToHttpResult(TypedResults.Ok, ValidationStatuses))
            .RequireIdempotencyKey(AuthorizeMutation)
            .Produces<AdminBanner>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    internal sealed record BannerStatusInput(bool? Enabled);

    private static ValueTask<Result<string>> AuthorizeMutation(EndpointFilterInvocationContext request)
    {
        var city = request.Arguments.OfType<BannerInput>().SingleOrDefault()?.CityId;
        var id = request.Arguments.OfType<Guid>().Select(value => (Guid?)value).SingleOrDefault();
        return request.Arguments.OfType<ISender>().Single().Send(new CheckAdminBannerMutationScope(
            AccessClaims.UserIdOf(request.HttpContext.User), id, city), request.HttpContext.RequestAborted);
    }
}
