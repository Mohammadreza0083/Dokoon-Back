using Dokoon.Modules.Geo.Application.Abstractions;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Geo.Infrastructure;

/// <summary>PostGIS reads. Also serves other modules through <see cref="IServiceAreaQuery"/>.</summary>
#pragma warning disable CS9113 // red phase: removed with the implementation
public sealed class GeoReadStore(GeoDbContext db) : IGeoReadStore, IServiceAreaQuery
{
    public Task<IReadOnlyList<CityView>> ListActiveCitiesAsync(CancellationToken ct) => throw new NotImplementedException();

    public Task<Guid?> FindCityAtAsync(GeoPoint point, CancellationToken ct) => throw new NotImplementedException();

    public Task<Guid?> CityAtAsync(GeoPoint point, CancellationToken ct) => FindCityAtAsync(point, ct);
}
