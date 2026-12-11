using System.Text;

namespace Dokoon.SharedKernel;

/// <summary>
/// Iranian bank account number (IBAN): "IR" plus 24 digits with a valid ISO 7064 mod-97 check.
/// Input may omit "IR", use Persian or Arabic digits, spaces or dashes; it is normalized first.
/// <see cref="ToString"/> is the masked form on purpose, so an accidental log never shows the account.
/// </summary>
public sealed record Sheba
{
    private const int DigitCount = 24;
    private const int MaxRawLength = 64;
    private static readonly Error Invalid = new("SHEBA_INVALID", "The Sheba number is invalid.", ErrorKind.Validation);

    private Sheba(string value) => Value = value;

    /// <summary>The full account number. Only banking code may read it.</summary>
    public string Value { get; }

    /// <summary>IR, the first two digits, stars and the last four digits: enough to recognize, not to use.</summary>
    public string Masked => $"IR{Value[2..4]} **** **** **** **** {Value[^4..]}";

    public static Result<Sheba> Create(string? raw)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > MaxRawLength)
        {
            return Invalid;
        }

        var normalized = Normalize(raw);
        if (!normalized.StartsWith("IR", StringComparison.Ordinal) && normalized.Length == DigitCount)
        {
            normalized = "IR" + normalized;
        }

        if (normalized.Length != 2 + DigitCount || !normalized.StartsWith("IR", StringComparison.Ordinal))
        {
            return Invalid;
        }

        foreach (var c in normalized.AsSpan(2))
        {
            if (c is < '0' or > '9')
            {
                return Invalid;
            }
        }

        return HasValidChecksum(normalized) ? new Sheba(normalized) : Invalid;
    }

    public override string ToString() => Masked;

    private static string Normalize(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (var c in raw.Trim())
        {
            if (c is ' ' or '-')
            {
                continue;
            }

            sb.Append(c switch
            {
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (c - '\u06F0')),
                >= '\u0660' and <= '\u0669' => (char)('0' + (c - '\u0660')),
                _ => char.ToUpperInvariant(c),
            });
        }

        return sb.ToString();
    }

    /// <summary>ISO 7064 mod-97: move the first four characters to the end, letters become numbers (I=18, R=27), remainder must be 1.</summary>
    private static bool HasValidChecksum(string sheba)
    {
        var rearranged = string.Concat(sheba.AsSpan(4), sheba.AsSpan(0, 4));
        var remainder = 0;
        foreach (var c in rearranged)
        {
            if (c is >= '0' and <= '9')
            {
                remainder = (remainder * 10 + (c - '0')) % 97;
                continue;
            }

            var value = c - 'A' + 10;
            remainder = ((remainder * 10 + (value / 10)) * 10 + (value % 10)) % 97;
        }

        return remainder == 1;
    }
}
