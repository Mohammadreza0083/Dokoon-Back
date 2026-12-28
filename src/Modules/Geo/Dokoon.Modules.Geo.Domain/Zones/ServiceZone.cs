using Dokoon.SharedKernel;
using NetTopologySuite.Geometries;

namespace Dokoon.Modules.Geo.Domain.Zones;

/// <summary>Where a city is served. A city may have several zones; a point on the border is inside.</summary>
public sealed class ServiceZone : AggregateRoot<Guid>
{
    public const int MaxNameLength = 100;

    private ServiceZone() { }

    private const double EarthRadiusKm = 6_371.0088;
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), Cities.City.Srid);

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

    public static ServiceZone CreateCircle(Guid cityId, GeoPoint center, double radiusKm)
    {
        ArgumentNullException.ThrowIfNull(center);
        if (radiusKm is not (>= 1 and <= 100))
        {
            throw new ArgumentOutOfRangeException(nameof(radiusKm));
        }

        const int vertices = 256;
        const double radians = Math.PI / 180;
        var latitude = center.Lat * radians;
        var longitude = center.Lng * radians;
        var arc = radiusKm / EarthRadiusKm;
        var ring = new Coordinate[vertices + 1];
        for (var i = 0; i < vertices; i++)
        {
            var bearing = i * (2 * Math.PI / vertices);
            var lat = Math.Asin(Math.Sin(latitude) * Math.Cos(arc) + Math.Cos(latitude) * Math.Sin(arc) * Math.Cos(bearing));
            var lng = longitude + Math.Atan2(Math.Sin(bearing) * Math.Sin(arc) * Math.Cos(latitude),
                Math.Cos(arc) - Math.Sin(latitude) * Math.Sin(lat));
            ring[i] = new Coordinate(lng / radians, lat / radians);
        }

        ring[vertices] = new Coordinate(ring[0]);
        return Create(cityId, "City delivery zone", Factory.CreateMultiPolygon([Factory.CreatePolygon(ring)]));
    }
}
