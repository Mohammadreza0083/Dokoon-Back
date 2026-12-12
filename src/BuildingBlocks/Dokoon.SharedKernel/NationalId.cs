using System.Text;

namespace Dokoon.SharedKernel;

/// <summary>
/// Iranian national id: ten digits with the official check digit. Input may use Persian or Arabic
/// digits. <see cref="ToString"/> is the masked form on purpose, so an accidental log never shows it.
/// </summary>
public sealed record NationalId
{
    private const int Length = 10;
    private static readonly Error Invalid = new("NATIONAL_ID_INVALID", "The national id is invalid.", ErrorKind.Validation);

    private NationalId(string value) => Value = value;

    /// <summary>The full id. Only identity checks may read it.</summary>
    public string Value { get; }

    public string Masked => "******" + Value[^4..];

    public static Result<NationalId> Create(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return Invalid;
        }

        var normalized = Normalize(raw);
        if (normalized.Length != Length)
        {
            return Invalid;
        }

        foreach (var c in normalized)
        {
            if (c is < '0' or > '9')
            {
                return Invalid;
            }
        }

        // 0000000000, 1111111111 and the like pass the arithmetic but are not real ids.
        if (normalized.Distinct().Count() == 1)
        {
            return Invalid;
        }

        var sum = 0;
        for (var i = 0; i < Length - 1; i++)
        {
            sum += (normalized[i] - '0') * (Length - i);
        }

        var remainder = sum % 11;
        var control = remainder < 2 ? remainder : 11 - remainder;
        return control == normalized[^1] - '0' ? new NationalId(normalized) : Invalid;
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
                _ => c,
            });
        }

        return sb.ToString();
    }
}
