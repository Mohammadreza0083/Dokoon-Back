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

    // TDD skeleton (E7)
    public double DistanceKmTo(GeoPoint other) => throw new NotImplementedException();

    /// <summary>Latitude in [-90, 90], longitude in [-180, 180]; NaN and infinity are refused.</summary>
    public static Result<GeoPoint> Create(double lat, double lng)
        => double.IsFinite(lat) && double.IsFinite(lng) && lat is >= -90 and <= 90 && lng is >= -180 and <= 180
            ? new GeoPoint(lat, lng)
            : Invalid;
}
