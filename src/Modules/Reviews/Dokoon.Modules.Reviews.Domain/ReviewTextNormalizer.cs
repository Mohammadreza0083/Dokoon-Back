using Dokoon.SharedKernel.Text;

namespace Dokoon.Modules.Reviews.Domain;

public static class ReviewTextNormalizer
{
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        // Search normalization treats ZWNJ as a word separator, while moderation removes it.
        return PersianText.Normalize(string.Concat(text.Where(c => c is not
            ('\u061C' or '\u200C' or '\u200E' or '\u200F' or >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069'))));
    }
}
