using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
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
    public ValidateOptionsResult Validate(string? name, MapOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.Enabled) return ValidateOptionsResult.Success;

        var errors = new List<string>();
        if (!MapHttp.ValidKey(options.Neshan.ApiKey)) errors.Add("Maps:Neshan:ApiKey is required.");
        if (!MapHttp.ValidKey(options.Balad.ApiKey)) errors.Add("Maps:Balad:ApiKey is required.");
        if (!MapHttp.HttpsBase(options.Neshan.BaseUrl)) errors.Add("Maps:Neshan:BaseUrl must be an absolute HTTPS base URL.");
        if (!MapHttp.HttpsBase(options.Balad.ReverseBaseUrl)) errors.Add("Maps:Balad:ReverseBaseUrl must be an absolute HTTPS base URL.");
        if (options.Neshan.MaxMatrixCells <= 0) errors.Add("Maps:Neshan:MaxMatrixCells must be positive.");
        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}

/// <summary>
/// Neshan. Header "Api-Key". Reverse: GET {BaseUrl}/v5/reverse?lat={lat}&amp;lng={lng}. Matrix: GET
/// {BaseUrl}/v1/distance-matrix?type={motorcycle|car}&amp;origins={lat,lng|...}&amp;destinations={lat,lng|...}.
/// Coordinates are lat,lng, invariant culture. Error statuses (400, 470, 480-485, 5xx), timeouts and unreadable bodies map
/// to <see cref="MapErrors.Unavailable"/> with a warning that names the status only. Verify against the official docs.
/// </summary>
public sealed class NeshanClient(HttpClient http, NeshanOptions options, ILogger<NeshanClient> logger, MapOptions? feature = null) : IRouteMatrix
{
    public const string Name = "Neshan";

    public async Task<Result<ReverseGeocodeResult>> ReverseAsync(GeoPoint point, CancellationToken ct)
    {
        if (feature?.Enabled == false) return MapErrors.Unavailable;

        using var request = CreateRequest("/v5/reverse", new()
        {
            ["lat"] = Coordinate(point.Lat),
            ["lng"] = Coordinate(point.Lng),
        });
        using var json = await MapHttp.ReadAsync(http, request, Name, logger, ct);
        if (json is null || !IsSuccess(json.RootElement)) return MapErrors.Unavailable;

        var body = json.RootElement;
        var address = MapHttp.Text(body, "formatted_address");
        return string.IsNullOrWhiteSpace(address) ? MapErrors.NoAddress
            : new ReverseGeocodeResult(address, MapHttp.Text(body, "city"), MapHttp.Text(body, "neighbourhood"), MapHttp.Text(body, "state"));
    }

    public async Task<Result<IReadOnlyList<IReadOnlyList<RouteLeg?>>>> MatrixAsync(
        IReadOnlyList<GeoPoint> origins, IReadOnlyList<GeoPoint> destinations, TravelMode mode, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(origins);
        ArgumentNullException.ThrowIfNull(destinations);
        if (feature?.Enabled == false) return MapErrors.Unavailable;
        if ((long)origins.Count * destinations.Count > options.MaxMatrixCells) return MapErrors.TooManyPoints;
        if (origins.Count == 0 || destinations.Count == 0)
        {
            return Result<IReadOnlyList<IReadOnlyList<RouteLeg?>>>.Success(
                Enumerable.Repeat<IReadOnlyList<RouteLeg?>>(Array.Empty<RouteLeg?>(), origins.Count).ToArray());
        }

        using var request = CreateRequest("/v1/distance-matrix", new()
        {
            ["type"] = mode switch
            {
                TravelMode.Car => "car",
                TravelMode.Motorcycle => "motorcycle",
                _ => throw new ArgumentOutOfRangeException(nameof(mode)),
            },
            ["origins"] = Points(origins),
            ["destinations"] = Points(destinations),
        });
        using var json = await MapHttp.ReadAsync(http, request, Name, logger, ct);
        if (json is null || !IsSuccess(json.RootElement) ||
            !MapHttp.Array(json.RootElement, "rows", out var rows) || rows.GetArrayLength() != origins.Count)
        {
            return MapErrors.Unavailable;
        }

        var matrix = new List<IReadOnlyList<RouteLeg?>>(origins.Count);
        foreach (var row in rows.EnumerateArray())
        {
            if (!MapHttp.Array(row, "elements", out var elements) || elements.GetArrayLength() != destinations.Count)
            {
                return MapErrors.Unavailable;
            }

            var legs = new List<RouteLeg?>(destinations.Count);
            foreach (var element in elements.EnumerateArray())
            {
                if (string.Equals(MapHttp.Text(element, "status"), "NoRoute", StringComparison.OrdinalIgnoreCase))
                {
                    legs.Add(null);
                }
                else if (IsSuccess(element) && TryMeasure(element, "distance", out var meters) && TryMeasure(element, "duration", out var seconds))
                {
                    legs.Add(new RouteLeg(meters, seconds));
                }
                else
                {
                    return MapErrors.Unavailable;
                }
            }

            matrix.Add(legs);
        }

        return Result<IReadOnlyList<IReadOnlyList<RouteLeg?>>>.Success(matrix);
    }

    private HttpRequestMessage CreateRequest(string path, Dictionary<string, string?> query)
    {
        var url = QueryHelpers.AddQueryString(options.BaseUrl.TrimEnd('/') + path, query);
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("Api-Key", options.ApiKey);
        return request;
    }

    private static bool TryMeasure(JsonElement element, string name, out int value)
    {
        value = 0;
        return MapHttp.Property(element, name, out var measurement) && MapHttp.Property(measurement, "value", out var number)
            && number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out value) && value >= 0;
    }

    private static bool IsSuccess(JsonElement element) => string.Equals(MapHttp.Text(element, "status"), "ok", StringComparison.OrdinalIgnoreCase);

    private static string Points(IReadOnlyList<GeoPoint> points)
        => string.Join('|', points.Select(point => Coordinate(point.Lat) + "," + Coordinate(point.Lng)));

    private static string Coordinate(double value) => value.ToString("G", CultureInfo.InvariantCulture);
}

/// <summary>
/// Balad reverse geocoding. Header "Authorization: Bearer {key}". GET {ReverseBaseUrl}/v1/?location={lng},{lat}:
/// note the order, lng first. City, neighbourhood and province come from components[].type. Verify against the docs.
/// </summary>
public sealed class BaladClient(HttpClient http, BaladOptions options, ILogger<BaladClient> logger)
{
    public const string Name = "Balad";

    public async Task<Result<ReverseGeocodeResult>> ReverseAsync(GeoPoint point, CancellationToken ct)
    {
        var location = FormattableString.Invariant($"{point.Lng:G},{point.Lat:G}");
        var url = QueryHelpers.AddQueryString(options.ReverseBaseUrl.TrimEnd('/') + "/v1/", "location", location);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
        using var json = await MapHttp.ReadAsync(http, request, Name, logger, ct);
        if (json is null || !MapHttp.Property(json.RootElement, "formatted_address", out _)) return MapErrors.Unavailable;

        var address = MapHttp.Text(json.RootElement, "formatted_address");
        if (string.IsNullOrWhiteSpace(address)) return MapErrors.NoAddress;

        string? city = null, neighbourhood = null, province = null;
        if (MapHttp.Array(json.RootElement, "components", out var components))
        {
            foreach (var component in components.EnumerateArray())
            {
                var name = MapHttp.Text(component, "name");
                switch (MapHttp.Text(component, "type"))
                {
                    case "city": city ??= name; break;
                    case "neighborhood": neighbourhood ??= name; break;
                    case "province": province ??= name; break;
                }
            }
        }

        return new ReverseGeocodeResult(address, city, neighbourhood, province);
    }
}

/// <summary>Neshan first, with Balad as a fallback for provider failures.</summary>
public sealed class FallbackReverseGeocoder(NeshanClient neshan, BaladClient balad, MapOptions options) : IReverseGeocoder
{
    public async Task<Result<ReverseGeocodeResult>> ReverseAsync(GeoPoint point, CancellationToken ct)
    {
        if (!options.Enabled) return MapErrors.Unavailable;
        var result = await neshan.ReverseAsync(point, ct);
        return result.IsFailure && result.Error == MapErrors.Unavailable ? await balad.ReverseAsync(point, ct) : result;
    }
}

internal static partial class MapHttp
{
    public static bool ValidKey(string? key) => !string.IsNullOrWhiteSpace(key) && key != "CHANGE_ME"
        && key.All(ch => ch is >= '!' and <= '~');

    public static bool HttpsBase(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0;

    public static async Task<JsonDocument?> ReadAsync(HttpClient http, HttpRequestMessage request, string provider, ILogger logger, CancellationToken ct)
    {
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            }

            LogFailure(logger, provider, (int)response.StatusCode);
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            LogFailure(logger, provider, null);
        }

        return null;
    }

    public static bool Property(JsonElement element, string name, out JsonElement property)
    {
        property = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out property);
    }

    public static bool Array(JsonElement element, string name, out JsonElement property)
        => Property(element, name, out property) && property.ValueKind == JsonValueKind.Array;

    public static string? Text(JsonElement element, string name)
        => Property(element, name, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Map provider {Provider} failed (HTTP {Status})")]
    private static partial void LogFailure(ILogger logger, string provider, int? status);
}
