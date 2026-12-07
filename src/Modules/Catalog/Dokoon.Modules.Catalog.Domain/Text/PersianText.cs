// TDD skeleton (E4): signatures only; the tests in Dokoon.Modules.Catalog.Tests define the behavior.
namespace Dokoon.Modules.Catalog.Domain.Text;

/// <summary>
/// One normal form for every Persian text the catalog stores for search and compares (names, queries,
/// suggestions): Arabic letter forms to Persian, no diacritics, tatweel or ZWNJ, ASCII digits, lower-case
/// Latin, single spaces, trimmed.
/// </summary>
public static class PersianText
{
    /// <returns>The normal form; an empty string for null or blank input.</returns>
    public static string Normalize(string? text) => throw new NotImplementedException();
}
