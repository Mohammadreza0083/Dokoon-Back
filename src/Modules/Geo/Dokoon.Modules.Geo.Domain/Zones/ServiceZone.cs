using Dokoon.SharedKernel;
using NetTopologySuite.Geometries;

namespace Dokoon.Modules.Geo.Domain.Zones;

/// <summary>Where a city is served. A city may have several zones; a point on the border is inside.</summary>
public sealed class ServiceZone : AggregateRoot<Guid>
{
    public const int MaxNameLength = 100;

    private ServiceZone() { }

    public Guid CityId { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary>SRID 4326, valid and not empty.</summary>
    public MultiPolygon Area { get; private set; } = MultiPolygon.Empty;

    public bool IsActive { get; private set; }

    /// <summary>A new zone is active. Throws for a wrong SRID, an invalid or empty area, or a bad name.</summary>
    public static ServiceZone Create(Guid cityId, string name, MultiPolygon area) => throw new NotImplementedException();

    public void Deactivate() => throw new NotImplementedException();
}
