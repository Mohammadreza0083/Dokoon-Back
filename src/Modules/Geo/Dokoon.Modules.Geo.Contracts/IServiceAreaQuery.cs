using Dokoon.SharedKernel;

namespace Dokoon.Modules.Geo.Contracts;

/// <summary>
/// The public, synchronous read other modules use (addresses in B-20, quotes in B-32): which city serves a point.
/// </summary>
public interface IServiceAreaQuery
{
    /// <returns>The serving city, or null when the point is outside every active zone.</returns>
    Task<Guid?> CityAtAsync(GeoPoint point, CancellationToken ct);
}
