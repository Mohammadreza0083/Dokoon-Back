using System.Security.Claims;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.OpenApi;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Application.Favorites;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Customers.Endpoints;

internal static class FavoriteEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        var routes = v1.MapGroup("/favorites/restaurants").WithTags("profile")
            .RequireAuthorization(AuthorizationPolicies.Customer).RequireRateLimiting(RateLimitPolicies.General);
        routes.MapGet("", async (string? cursor, int? limit, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListFavoritesQuery(AccessClaims.UserIdOf(user), new PageRequest(cursor, limit ?? 20)), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("List the customer's saved restaurants, newest first").Produces<CursorPage<RestaurantCardDto>>()
            .WithStandardErrors().ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .AddEndpointFilter(static (context, next) =>
            {
                context.HttpContext.Response.Headers.CacheControl = "private, no-store";
                return next(context);
            });

        routes.MapPut("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new SaveFavoriteCommand(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(TypedResults.NoContent))
            .WithSummary("Save a restaurant").Produces(StatusCodes.Status204NoContent).WithStandardErrors()
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        routes.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new DeleteFavoriteCommand(AccessClaims.UserIdOf(user), id), ct)).ToHttpResult(TypedResults.NoContent))
            .WithSummary("Remove a saved restaurant").Produces(StatusCodes.Status204NoContent).WithStandardErrors();
    }
}
