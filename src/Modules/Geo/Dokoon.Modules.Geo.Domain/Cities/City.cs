using Dokoon.SharedKernel;
using NetTopologySuite.Geometries;

namespace Dokoon.Modules.Geo.Domain.Cities;

/// <summary>A city the service runs in. Names are data entered by the admin (B-56), never code.</summary>
public sealed class City : AggregateRoot<Guid>
{
    public const int MaxNameLength = 100;
    public const int Srid = 4326;

    private static readonly GeometryFactory Factory = new(new PrecisionModel(), Srid);

    private City() { }

    public string Name { get; private set; } = string.Empty;

    /// <summary>x = longitude, y = latitude, SRID 4326.</summary>
    public Point Center { get; private set; } = Point.Empty;

    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; }
    public double? DeliveryRadiusKm { get; private set; }
    public CityOperatingHours? OperatingHours { get; private set; }
    public string? SupportPhone { get; private set; }

    /// <summary>A new city is active. Throws for an empty or too long name.</summary>
    public static City Create(string name, GeoPoint center, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(center);
        return new City
        {
            Id = Ids.New(),
            Name = GeoNames.Clean(name, MaxNameLength, nameof(name)),
            Center = Factory.CreatePoint(new Coordinate(center.Lng, center.Lat)),
            SortOrder = sortOrder,
            IsActive = true,
        };
    }

    public void Rename(string name) => Name = GeoNames.Clean(name, MaxNameLength, nameof(name));

    public void ConfigureService(string name, GeoPoint center, double radiusKm, CityOperatingHours hours, string? supportPhone, bool active)
    {
        ArgumentNullException.ThrowIfNull(center);
        ArgumentNullException.ThrowIfNull(hours);
        Rename(name);
        Center = Factory.CreatePoint(new Coordinate(center.Lng, center.Lat));
        DeliveryRadiusKm = radiusKm;
        OperatingHours = hours;
        SupportPhone = supportPhone;
        IsActive = active;
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
