using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Dokoon.Modules.Dispatch.Infrastructure;


/// <summary>
/// Candidate couriers from PostGIS (online, free, fresh position, within the radius, never offered
/// this job), nearest first; Onboarding's directory then drops anyone who may not work.
/// </summary>
public sealed class NearbyCouriers(DispatchDbContext db, ICourierDirectory couriers, DispatchOptions options) : INearbyCouriers
{
    public async Task<IReadOnlyList<Guid>> FindAsync(GeoPoint restaurant, double radiusKm, int take, Guid jobId,
        DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(restaurant);
        var point = new Point(restaurant.Lng, restaurant.Lat) { SRID = 4326 };
        var freshSince = now.AddSeconds(-options.LocationFreshSeconds);
        var candidates = await db.Database.SqlQuery<Guid>($"""
            SELECT p.user_id AS "Value"
            FROM dispatch.courier_presence p
            WHERE p.online
              AND p.active_job_id IS NULL
              AND p.location IS NOT NULL
              AND p.located_at >= {freshSince}
              AND ST_DWithin(p.location, {point}, {radiusKm * 1000})
              AND NOT EXISTS (
                  SELECT 1 FROM dispatch.delivery_offers o
                  WHERE o.job_id = {jobId} AND o.courier_user_id = p.user_id)
            ORDER BY ST_Distance(p.location, {point})
            LIMIT {take}
            """).ToListAsync(ct);

        var allowed = new List<Guid>(candidates.Count);
        foreach (var courier in candidates)
        {
            if (await couriers.CanWorkAsync(courier, ct))
            {
                allowed.Add(courier);
            }
        }

        return allowed;
    }
}
