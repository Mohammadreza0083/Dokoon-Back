using Dokoon.Modules.Geo.Application.Abstractions;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Dokoon.Modules.Geo.Infrastructure;

/// <summary>PostGIS reads. Also serves other modules through <see cref="IServiceAreaQuery"/>.</summary>
public sealed class GeoReadStore(GeoDbContext db) : IGeoReadStore, IServiceAreaQuery, ICityDirectory, IPublicCityNames, ICitySummaryDirectory
{
    /// <summary>E3 T2: exists and is active.</summary>
    public Task<bool> IsActiveAsync(Guid cityId, CancellationToken ct)
        => db.Cities.AnyAsync(city => city.Id == cityId && city.IsActive, ct);

    public Task<string?> GetNameAsync(Guid cityId, CancellationToken ct)
        => db.Cities.Where(city => city.Id == cityId && city.IsActive)
            .Select(city => city.Name)
            .SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<CitySummary>> ListAsync(Guid? cityId, CancellationToken ct)
        => await db.Cities.AsNoTracking().Where(city => cityId == null || city.Id == cityId)
            .OrderBy(city => city.SortOrder).ThenBy(city => city.Name).ThenBy(city => city.Id)
            .Select(city => new CitySummary(city.Id, city.Name, city.IsActive)).ToArrayAsync(ct);

    private static readonly GeometryFactory Factory = new(new PrecisionModel(), City.Srid);

    public async Task<IReadOnlyList<CityView>> ListActiveCitiesAsync(CancellationToken ct)
        => await db.Cities.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new CityView(c.Id, c.Name, c.Center.Y, c.Center.X))
            .ToListAsync(ct);

    public async Task<Guid?> FindCityAtAsync(GeoPoint point, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(point);
        var at = Factory.CreatePoint(new Coordinate(point.Lng, point.Lat)); // x = lng, y = lat

        // Covers, not Contains: a point on the border is inside. Translated to ST_Covers and served by the GIST index.
        var match = await (
                from zone in db.Zones.AsNoTracking()
                join city in db.Cities.AsNoTracking() on zone.CityId equals city.Id
                where zone.IsActive && city.IsActive && zone.Area.Covers(at)
                orderby city.SortOrder, city.Name, city.Id
                select (Guid?)city.Id)
            .FirstOrDefaultAsync(ct);
        return match;
    }

    public async Task<IReadOnlyList<int>> IndicesInCityAsync(Guid cityId, IReadOnlyList<GeoPoint> locations, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(locations);
        if (locations.Count == 0)
        {
            return [];
        }

        var lng = locations.Select(location => location.Lng).ToArray();
        var lat = locations.Select(location => location.Lat).ToArray();
        return await db.Database.SqlQuery<int>($"""
            SELECT (location.ordinality - 1)::integer AS "Value"
            FROM unnest({lng}, {lat}) WITH ORDINALITY AS location(lng, lat, ordinality)
            JOIN LATERAL (
                SELECT city.id
                FROM geo.service_zones zone
                JOIN geo.cities city ON city.id = zone.city_id
                WHERE zone.is_active AND city.is_active
                  AND ST_Covers(zone.area, ST_SetSRID(ST_MakePoint(location.lng, location.lat), 4326))
                ORDER BY city.sort_order, city.name, city.id
                LIMIT 1
            ) match ON match.id = {cityId}
            """).ToArrayAsync(ct);
    }

    public Task<Guid?> CityAtAsync(GeoPoint point, CancellationToken ct) => FindCityAtAsync(point, ct);
}
