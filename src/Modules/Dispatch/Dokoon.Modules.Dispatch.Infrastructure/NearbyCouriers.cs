using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Dokoon.Modules.Dispatch.Infrastructure;

public sealed class NearbyCouriers(DispatchDbContext db, ICourierDirectory couriers, IServiceAreaQuery areas,
    DispatchOptions options) : INearbyCouriers
{
    public async Task<IReadOnlyList<Guid>> FindAsync(GeoPoint restaurant, Guid cityId, double? radiusKm, DateTimeOffset now,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(restaurant);
        var point = new Point(restaurant.Lng, restaurant.Lat) { SRID = 4326 };
        var freshSince = now.AddSeconds(-options.LocationFreshSeconds);
        var matchRadius = radiusKm.HasValue;
        var radiusMeters = radiusKm.GetValueOrDefault() * 1000;
        var candidates = await db.Database.SqlQuery<Candidate>($"""
            SELECT p.user_id AS "Id", ST_Y(p.location::geometry) AS "Lat", ST_X(p.location::geometry) AS "Lng"
            FROM dispatch.courier_presence p
            WHERE p.online
              AND p.active_job_id IS NULL
              AND p.location IS NOT NULL
              AND p.located_at >= {freshSince}
              AND (NOT {matchRadius} OR ST_DWithin(p.location, {point}, {radiusMeters}))
            ORDER BY ST_Distance(p.location, {point}), p.user_id
            """).ToArrayAsync(ct);

        var positions = candidates.Select(row => GeoPoint.Create(row.Lat, row.Lng).Value).ToArray();
        var eligible = await areas.IndicesInCityAsync(cityId, positions, ct);
        var allowed = new List<Guid>(eligible.Count);
        foreach (var index in eligible.Order())
        {
            var courier = candidates[index].Id;
            if (await couriers.CanWorkAsync(courier, ct))
            {
                allowed.Add(courier);
            }
        }

        return allowed;
    }

    private sealed record Candidate(Guid Id, double Lat, double Lng);
}
