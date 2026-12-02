using Dokoon.SharedKernel;
using NetTopologySuite.Geometries;

namespace Dokoon.Modules.Geo.Domain.Cities;

/// <summary>A city the service runs in. Names are data entered by the admin (B-56), never code.</summary>
public sealed class City : AggregateRoot<Guid>
{
    public const int MaxNameLength = 100;
    public const int Srid = 4326;

    private City() { }

    public string Name { get; private set; } = string.Empty;

    /// <summary>x = longitude, y = latitude, SRID 4326.</summary>
    public Point Center { get; private set; } = Point.Empty;

    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; }

    /// <summary>A new city is active. Throws for an empty or too long name.</summary>
    public static City Create(string name, GeoPoint center, int sortOrder) => throw new NotImplementedException();

    public void Deactivate() => throw new NotImplementedException();

    public void Activate() => throw new NotImplementedException();
}
