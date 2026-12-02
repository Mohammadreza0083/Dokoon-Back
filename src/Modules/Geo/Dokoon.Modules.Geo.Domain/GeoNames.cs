namespace Dokoon.Modules.Geo.Domain;

internal static class GeoNames
{
    /// <summary>Trimmed, not empty, not longer than <paramref name="max"/>; throws otherwise.</summary>
    public static string Clean(string? value, int max, string parameter)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new ArgumentException("A name is required.", parameter);
        }

        return trimmed.Length <= max ? trimmed : throw new ArgumentException($"A name is at most {max} characters.", parameter);
    }
}
