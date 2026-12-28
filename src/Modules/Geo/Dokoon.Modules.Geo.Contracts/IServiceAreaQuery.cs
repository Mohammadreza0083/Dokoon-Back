using Dokoon.SharedKernel;

namespace Dokoon.Modules.Geo.Contracts;

/// <summary>
/// The public, synchronous read other modules use (addresses in B-20, quotes in B-32): which city serves a point.
/// </summary>
public interface IServiceAreaQuery
{
    /// <returns>The serving city, or null when the point is outside every active zone.</returns>
    Task<Guid?> CityAtAsync(GeoPoint point, CancellationToken ct);

    /// <summary>Returns input indexes whose authoritative serving city equals the given city.</summary>
    async Task<IReadOnlyList<int>> IndicesInCityAsync(Guid cityId, IReadOnlyList<GeoPoint> locations, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(locations);
        var indexes = new List<int>();
        for (int index = 0; index < locations.Count; index++)
        {
            if (await CityAtAsync(locations[index], ct) == cityId)
            {
                indexes.Add(index);
            }
        }

        return indexes;
    }
}
