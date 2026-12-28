using Dokoon.SharedKernel;

namespace Dokoon.Modules.Content.Domain;

/// <summary>Boot configuration of the customer app. One row; edited by the admin (B-56).</summary>
public sealed class AppConfig : AggregateRoot<Guid>
{
    /// <summary>Map providers the contract knows (owner decision: both Iranian providers, Neshan and Balad).</summary>
    public static readonly IReadOnlySet<string> KnownMaps = new HashSet<string>(StringComparer.Ordinal) { "neshan", "balad" };

    public const int MaxFeatureNameLength = 64;

    private AppConfig() { }

    public string MinVersion { get; private set; } = string.Empty;
    public bool Maintenance { get; private set; }
    public IReadOnlyList<string> Maps { get; private set; } = [];
    public string DefaultMap { get; private set; } = string.Empty;
    public IReadOnlyDictionary<string, bool> Features { get; private set; } = new Dictionary<string, bool>();

    /// <summary>
    /// Throws for a version that is not "major.minor.patch", no map, an unknown map, a default map that is
    /// not enabled, or a feature name that is empty or longer than 64.
    /// </summary>
    public static AppConfig Create(string minVersion, bool maintenance, IReadOnlyList<string> maps, string defaultMap, IReadOnlyDictionary<string, bool> features)
    {
        var config = new AppConfig { Id = Ids.New() };
        config.Update(minVersion, maintenance, maps, defaultMap, features);
        return config;
    }

    public void Update(string minVersion, bool maintenance, IReadOnlyList<string> maps, string defaultMap,
        IReadOnlyDictionary<string, bool> features)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(features);
        if (!IsVersion(minVersion))
        {
            throw new ArgumentException("The minimum version must be major.minor.patch.", nameof(minVersion));
        }

        if (maps.Count == 0 || maps.Any(m => !KnownMaps.Contains(m)) || maps.Distinct(StringComparer.Ordinal).Count() != maps.Count)
        {
            throw new ArgumentException("Enable at least one known map, each once.", nameof(maps));
        }

        if (!maps.Contains(defaultMap, StringComparer.Ordinal))
        {
            throw new ArgumentException("The default map must be enabled.", nameof(defaultMap));
        }

        if (features.Keys.Any(k => string.IsNullOrWhiteSpace(k) || k.Length > MaxFeatureNameLength))
        {
            throw new ArgumentException($"Feature names are 1..{MaxFeatureNameLength} characters.", nameof(features));
        }

        MinVersion = minVersion;
        Maintenance = maintenance;
        Maps = maps.ToList();
        DefaultMap = defaultMap;
        Features = new Dictionary<string, bool>(features, StringComparer.Ordinal);
    }

    public static bool IsVersion(string? value)
    {
        var parts = value?.Split('.');
        return parts is { Length: 3 } && parts.All(p => p.Length is > 0 and <= 5 && p.All(char.IsAsciiDigit));
    }
}
