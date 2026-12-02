namespace Dokoon.Modules.Content.Domain;

internal static class Text
{
    /// <summary>Trimmed, not empty, not longer than <paramref name="max"/>; throws otherwise.</summary>
    public static string Required(string? value, int max, string parameter)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new ArgumentException("A value is required.", parameter);
        }

        return trimmed.Length <= max ? trimmed : throw new ArgumentException($"At most {max} characters.", parameter);
    }

    /// <summary>Null for empty input; otherwise as <see cref="Required"/>.</summary>
    public static string? Optional(string? value, int max, string parameter)
        => string.IsNullOrWhiteSpace(value) ? null : Required(value, max, parameter);
}
