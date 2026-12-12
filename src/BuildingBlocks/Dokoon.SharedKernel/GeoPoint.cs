namespace Dokoon.SharedKernel;

/// <summary>A WGS84 position as the contracts send it: {lat, lng}. Storage uses (x = lng, y = lat).</summary>
public sealed record GeoPoint
{
    public static readonly Error Invalid = new("GEO_INVALID", "The location is invalid.", ErrorKind.Validation);

    private GeoPoint(double lat, double lng)
    {
        Lat = lat;
        Lng = lng;
    }

    public double Lat { get; }
    public double Lng { get; }

    /// <summary>Great-circle distance in kilometres (haversine, mean Earth radius 6371.0088 km).</summary>
    public double DistanceKmTo(GeoPoint other)
    {
        ArgumentNullException.ThrowIfNull(other);
        const double earthRadiusKm = 6371.0088;
        var dLat = Radians(other.Lat - Lat);
        var dLng = Radians(other.Lng - Lng);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(Radians(Lat)) * Math.Cos(Radians(other.Lat)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return earthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static double Radians(double degrees) => degrees * Math.PI / 180;

    /// <summary>Latitude in [-90, 90], longitude in [-180, 180]; NaN and infinity are refused.</summary>
    public static Result<GeoPoint> Create(double lat, double lng)
        => double.IsFinite(lat) && double.IsFinite(lng) && lat is >= -90 and <= 90 && lng is >= -180 and <= 180
            ? new GeoPoint(lat, lng)
            : Invalid;
}
