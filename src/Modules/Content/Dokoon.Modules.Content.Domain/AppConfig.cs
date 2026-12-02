using Dokoon.SharedKernel;

namespace Dokoon.Modules.Content.Domain;

/// <summary>Boot configuration of the customer app. One row; edited by the admin (B-56).</summary>
public sealed class AppConfig : AggregateRoot<Guid>
{
    /// <summary>Map providers the contract knows.</summary>
    public static readonly IReadOnlySet<string> KnownMaps = new HashSet<string>(StringComparer.Ordinal) { "neshan", "balad" };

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
        => throw new NotImplementedException();
}
