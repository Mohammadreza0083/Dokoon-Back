using NetTopologySuite.Geometries;

namespace Dokoon.Modules.Geo.Tests;

/// <summary>Test geometry. Coordinates are (x = lng, y = lat), SRID 4326.</summary>
internal static class GeoShapes
{
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);

    /// <summary>An axis-aligned box from (lng1, lat1) to (lng2, lat2).</summary>
    public static MultiPolygon Box(double lng1, double lat1, double lng2, double lat2, int srid = 4326)
    {
        var factory = srid == 4326 ? Factory : new GeometryFactory(new PrecisionModel(), srid);
        var ring = factory.CreateLinearRing(
        [
            new Coordinate(lng1, lat1), new Coordinate(lng2, lat1), new Coordinate(lng2, lat2),
            new Coordinate(lng1, lat2), new Coordinate(lng1, lat1),
        ]);
        return factory.CreateMultiPolygon([factory.CreatePolygon(ring)]);
    }

    /// <summary>A self-intersecting "bow tie": not a valid polygon.</summary>
    public static MultiPolygon BowTie()
    {
        var ring = Factory.CreateLinearRing(
        [
            new Coordinate(0, 0), new Coordinate(1, 1), new Coordinate(1, 0), new Coordinate(0, 1), new Coordinate(0, 0),
        ]);
        return Factory.CreateMultiPolygon([Factory.CreatePolygon(ring)]);
    }
}
