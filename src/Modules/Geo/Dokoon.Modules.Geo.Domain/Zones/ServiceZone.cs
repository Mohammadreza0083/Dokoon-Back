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
    public static ServiceZone Create(Guid cityId, string name, MultiPolygon area)
    {
        ArgumentNullException.ThrowIfNull(area);
        if (cityId == Guid.Empty)
        {
            throw new ArgumentException("A zone belongs to a city.", nameof(cityId));
        }

        if (area.SRID != Cities.City.Srid)
        {
            throw new ArgumentException($"The area must use SRID {Cities.City.Srid}.", nameof(area));
        }

        if (area.IsEmpty || !area.IsValid)
        {
            throw new ArgumentException("The area must be a valid, non-empty multipolygon.", nameof(area));
        }

        return new ServiceZone
        {
            Id = Ids.New(),
            CityId = cityId,
            Name = GeoNames.Clean(name, MaxNameLength, nameof(name)),
            Area = area,
            IsActive = true,
        };
    }

    public void Deactivate() => IsActive = false;
}
