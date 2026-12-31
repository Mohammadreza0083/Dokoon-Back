using System.Security.Claims;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Catalog.Application.Discovery;
using Dokoon.Modules.Catalog.Contracts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Catalog.Endpoints;

internal static class DiscoveryEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var catalog = v1.MapGroup("").WithTags("discovery").RequireRateLimiting(RateLimitPolicies.Public);
        catalog.MapGet("/restaurants", async ([AsParameters] RestaurantParameters p, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListRestaurantsQuery(p.Lat, p.Lng, p.Category, p.Sort, p.OpenNow,
                    p.HasDiscount, p.MinRating, p.Tags, p.Cursor, p.Limit ?? 20, ExploreEndpoints.OptionalCustomer(user), p.Q), ct)).ToHttpResult(TypedResults.Ok))
            .AllowAnonymous()
            .AddEndpointFilter(ExploreEndpoints.PrivateResponse)
            .WithSummary("Browse the restaurants that can deliver")
            .WithDescription("q searches the restaurant name, the subtitle and the dish names (up to 80 characters).")
            .Produces<CursorPage<RestaurantCardDto>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        catalog.MapGet("/restaurants/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetRestaurantQuery(id, ExploreEndpoints.OptionalCustomer(user)), ct)).ToHttpResult(TypedResults.Ok))
            .AllowAnonymous()
            .AddEndpointFilter(ExploreEndpoints.PrivateResponse)
            .WithSummary("Read a public restaurant page")
            .Produces<RestaurantDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        catalog.MapGet("/restaurants/{id:guid}/menu", async (Guid id, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetMenuQuery(id), ct)).ToHttpResult(TypedResults.Ok))
            .AllowAnonymous()
            .WithSummary("Read a public restaurant menu")
            .ExemptFromPaging("A restaurant menu has at most 50 categories and 500 foods.")
            .Produces<IReadOnlyList<MenuCategoryDto>>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        catalog.MapGet("/foods/{id:guid}", async (Guid id, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetFoodQuery(id), ct)).ToHttpResult(TypedResults.Ok))
            .AllowAnonymous()
            .WithSummary("Read a public food page")
            .Produces<FoodDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    internal sealed record RestaurantParameters(double? Lat, double? Lng, Guid? Category, string? Sort, bool? OpenNow,
        bool? HasDiscount, double? MinRating, string[]? Tags, string? Cursor, int? Limit, string? Q);
}
