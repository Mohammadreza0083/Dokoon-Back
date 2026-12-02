using Dokoon.SharedKernel;

namespace Dokoon.Modules.Geo.Application.Abstractions;

/// <summary>A city as the read side sees it; entities stay in the Infrastructure layer.</summary>
public sealed record CityView(Guid Id, string Name, double Lat, double Lng);

public interface IGeoReadStore
{
    /// <summary>Active cities, by sort order and then name.</summary>
    Task<IReadOnlyList<CityView>> ListActiveCitiesAsync(CancellationToken ct);

    /// <summary>The active city whose active zone covers the point (border included); the lowest sort order wins an overlap.</summary>
    Task<Guid?> FindCityAtAsync(GeoPoint point, CancellationToken ct);
}
