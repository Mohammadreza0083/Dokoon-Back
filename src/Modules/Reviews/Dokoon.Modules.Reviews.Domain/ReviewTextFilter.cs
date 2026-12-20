using System.Text.RegularExpressions;

namespace Dokoon.Modules.Reviews.Domain;

public sealed record ReviewFlags(bool BannedTerm, bool Phone, bool Link)
{
    public bool Any => BannedTerm || Phone || Link;
}

public static partial class ReviewTextFilter
{
    [GeneratedRegex(@"\d(?:[\s._-]*\d){7}", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex DigitRun();

    [GeneratedRegex(@"https?://|www\s*[.\u066B]|t\s*[.\u066B]\s*me\s*/|@[a-z0-9_]{4,}|[a-z0-9-]+\s*[.\u066B]\s*(?:ir|com|net|org|me|io|app|co)\b",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex LinkPattern();

    public static ReviewFlags Inspect(string? text, IReadOnlyCollection<string> normalizedBannedTerms)
    {
        ArgumentNullException.ThrowIfNull(normalizedBannedTerms);
        if (string.IsNullOrWhiteSpace(text))
        {
            return new ReviewFlags(false, false, false);
        }

        var normalized = ReviewTextNormalizer.Normalize(text);
        var compact = normalized.Replace(" ", "", StringComparison.Ordinal);
        var banned = normalizedBannedTerms.Any(term => term.Length > 0
            && compact.Contains(term.Replace(" ", "", StringComparison.Ordinal), StringComparison.Ordinal));
        // Every mobile format in the moderation rules has at least eight digits after ignoring separators.
        return new ReviewFlags(banned, DigitRun().IsMatch(normalized), LinkPattern().IsMatch(normalized));
    }
}
