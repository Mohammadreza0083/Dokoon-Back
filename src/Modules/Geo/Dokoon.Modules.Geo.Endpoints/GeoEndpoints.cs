using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Geo.Application.CheckZone;
using Dokoon.Modules.Geo.Application.GetCities;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Dokoon.Modules.Geo.Endpoints;

/// <summary>B-16. Thin: bind, send one query, map the result.</summary>
internal static class GeoEndpoints
{
    private const string Tag = "discovery";

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/cities", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new GetCitiesQuery(), ct)).ToHttpResult(TypedResults.Ok))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Public)
            .WithTags(Tag)
            .WithSummary("Active cities")
            .WithDescription("The cities the service runs in, by the admin's order, each with its map center as {lat, lng}.")
            .ExemptFromPaging("Admin-curated list of service cities.")
            .Produces<IReadOnlyList<CityDto>>()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        // The contract lists no "security: []" here, so the global bearer requirement applies.
        v1.MapGet("/geo/zone-check", async (double lat, double lng, ISender sender, CancellationToken ct)
                => (await sender.Send(new CheckZoneQuery(lat, lng), ct)).ToHttpResult(TypedResults.Ok))
            .WithTags(Tag)
            .WithSummary("Is this location served?")
            .WithDescription(
                "Answers inZone and the serving cityId for a WGS84 point. A point on a zone border is inside. "
                + "Coordinates outside lat [-90, 90] or lng [-180, 180] answer 422; missing or non-numeric ones answer 400.")
            .Produces<ZoneCheckDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }
}
