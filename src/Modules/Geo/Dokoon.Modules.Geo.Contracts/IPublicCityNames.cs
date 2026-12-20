namespace Dokoon.Modules.Geo.Contracts;

/// <summary>Looks up display names from the public city directory.</summary>
public interface IPublicCityNames
{
    /// <returns>The city's public name, or null if the city is missing or inactive.</returns>
    Task<string?> GetNameAsync(Guid cityId, CancellationToken ct);
}
