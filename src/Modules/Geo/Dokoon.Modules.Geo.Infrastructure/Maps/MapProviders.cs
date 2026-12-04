// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.Modules.Geo.Contracts;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Geo.Infrastructure.Maps;

/// <summary>Section "Maps". Keys only from the environment: Maps__Neshan__ApiKey, Maps__Balad__ApiKey.</summary>
public sealed class MapOptions
{
    public const string Section = "Maps";

    public NeshanOptions Neshan { get; set; } = new();
    public BaladOptions Balad { get; set; } = new();

    /// <summary>When false (tests, local runs) the adapters answer <see cref="MapErrors.Unavailable"/> without calling out.</summary>
    public bool Enabled { get; set; }
}

public sealed class NeshanOptions
{
    public string BaseUrl { get; set; } = "https://api.neshan.org";
    public string? ApiKey { get; set; }

    /// <summary>Most origin x destination cells in one matrix request.</summary>
    public int MaxMatrixCells { get; set; } = 100;
}

public sealed class BaladOptions
{
    public string ReverseBaseUrl { get; set; } = "https://reverse-geocoding.services.balad.ir";

    /// <summary>The private server key (IP-restricted). The public browser key never goes here.</summary>
    public string? ApiKey { get; set; }
}

/// <summary>
/// Enabled maps need both keys and absolute https base URLs (fail-closed). Messages never contain a key. E3 T7.
/// </summary>
public sealed class MapOptionsValidator : IValidateOptions<MapOptions>
{
    public ValidateOptionsResult Validate(string? name, MapOptions options) => throw new NotImplementedException();
}

/// <summary>
/// Neshan. Header "Api-Key". Reverse: GET {BaseUrl}/v5/reverse?lat={lat}&amp;lng={lng}. Matrix: GET
/// {BaseUrl}/v1/distance-matrix?type={motorcycle|car}&amp;origins={lat,lng|...}&amp;destinations={lat,lng|...}.
/// Coordinates are lat,lng, invariant culture. Error statuses (400, 470, 480-485, 5xx), timeouts and unreadable bodies map
/// to <see cref="MapErrors.Unavailable"/> with a warning that names the status only. Verify against the official docs.
/// </summary>
public sealed class NeshanClient(HttpClient http, NeshanOptions options, ILogger<NeshanClient> logger) : IRouteMatrix
{
    public const string Name = "Neshan";

    public Task<Result<ReverseGeocodeResult>> ReverseAsync(GeoPoint point, CancellationToken ct) => throw new NotImplementedException();

    public Task<Result<IReadOnlyList<IReadOnlyList<RouteLeg?>>>> MatrixAsync(
        IReadOnlyList<GeoPoint> origins, IReadOnlyList<GeoPoint> destinations, TravelMode mode, CancellationToken ct)
        => throw new NotImplementedException();
}

/// <summary>
/// Balad reverse geocoding. Header "Authorization: Bearer {key}". GET {ReverseBaseUrl}/v1/?location={lng},{lat}:
/// note the order, lng first. City, neighbourhood and province come from components[].type. Verify against the docs.
/// </summary>
public sealed class BaladClient(HttpClient http, BaladOptions options, ILogger<BaladClient> logger)
{
    public const string Name = "Balad";

    public Task<Result<ReverseGeocodeResult>> ReverseAsync(GeoPoint point, CancellationToken ct) => throw new NotImplementedException();
}

/// <summary>Neshan first; Balad when Neshan is unavailable. NoAddress from Neshan is final (Balad is not asked).</summary>
public sealed class FallbackReverseGeocoder(NeshanClient neshan, BaladClient balad, MapOptions options) : IReverseGeocoder
{
    public Task<Result<ReverseGeocodeResult>> ReverseAsync(GeoPoint point, CancellationToken ct) => throw new NotImplementedException();
}
