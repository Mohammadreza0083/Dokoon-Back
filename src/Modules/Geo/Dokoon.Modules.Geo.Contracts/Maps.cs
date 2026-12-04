using Dokoon.SharedKernel;

namespace Dokoon.Modules.Geo.Contracts;

/// <summary>A suggested address text for a point (B-20). Never decides service coverage: PostGIS does.</summary>
public sealed record ReverseGeocodeResult(string FormattedAddress, string? City, string? Neighbourhood, string? Province);

/// <summary>Neshan first, Balad on failure (owner decision 11). Provider responses never reach a client raw.</summary>
public interface IReverseGeocoder
{
    Task<Result<ReverseGeocodeResult>> ReverseAsync(GeoPoint point, CancellationToken ct);
}

public enum TravelMode { Motorcycle, Car }

/// <summary>Road distance and time of one origin-destination pair.</summary>
public sealed record RouteLeg(int DistanceMeters, int DurationSeconds);

/// <summary>Road distances for quotes (B-32) and courier matching (B-38). Neshan only: Balad has no matrix.</summary>
public interface IRouteMatrix
{
    /// <returns>One row per origin, one cell per destination; a null cell means no route was found.</returns>
    Task<Result<IReadOnlyList<IReadOnlyList<RouteLeg?>>>> MatrixAsync(
        IReadOnlyList<GeoPoint> origins, IReadOnlyList<GeoPoint> destinations, TravelMode mode, CancellationToken ct);
}

public static class MapErrors
{
    /// <summary>Every provider failure (key, quota, rate, 5xx, timeout, bad body): the caller degrades, the client sees this.</summary>
    public static readonly Error Unavailable = new("MAPS_UNAVAILABLE", "The map service is not available right now.", ErrorKind.Unexpected);

    /// <summary>The provider found no address for the point.</summary>
    public static readonly Error NoAddress = new("ADDRESS_NOT_FOUND", "No address was found for this location.", ErrorKind.NotFound);

    /// <summary>Neshan's matrix allows a limited number of cells per request.</summary>
    public static readonly Error TooManyPoints = new("MAPS_TOO_MANY_POINTS", "Too many points for one request.", ErrorKind.Validation);
}
