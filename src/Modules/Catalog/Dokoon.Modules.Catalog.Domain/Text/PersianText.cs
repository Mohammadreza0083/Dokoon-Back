using System.Globalization;
using System.Text;

namespace Dokoon.Modules.Catalog.Domain.Text;

/// <summary>
/// One normal form for every Persian text the catalog stores for search and compares (names, queries,
/// suggestions): Arabic letter forms to Persian, no diacritics, tatweel or ZWNJ, ASCII digits, lower-case
/// Latin, single spaces, trimmed.
/// </summary>
public static class PersianText
{
    /// <returns>The normal form; an empty string for null or blank input.</returns>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var result = new StringBuilder(text.Length);
        var needsSpace = false;
        foreach (var character in text)
        {
            if (character == '\u0640'
                || (character is >= '\u0600' and <= '\u08FF' && char.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark))
            {
                continue;
            }

            if (character == '\u200C' || char.IsWhiteSpace(character))
            {
                needsSpace = result.Length > 0;
                continue;
            }

            if (needsSpace)
            {
                result.Append(' ');
                needsSpace = false;
            }

            result.Append(character switch
            {
                '\u0649' or '\u064A' => '\u06CC',
                '\u0643' => '\u06A9',
                '\u0629' => '\u0647',
                '\u0623' or '\u0625' => '\u0627',
                >= '\u0660' and <= '\u0669' => (char)('0' + character - '\u0660'),
                >= '\u06F0' and <= '\u06F9' => (char)('0' + character - '\u06F0'),
                _ => char.ToLowerInvariant(character),
            });
        }

        return result.ToString();
    }
}
