using System.Text;
using System.Text.RegularExpressions;

namespace Dokoon.SharedKernel;

/// <summary>Iranian mobile number in the canonical form 09xxxxxxxxx.</summary>
public sealed partial record PhoneNumber
{
    private const int MaxRawLength = 32;
    private static readonly Error Invalid = new("PHONE_INVALID", "The mobile number is invalid.", ErrorKind.Validation);

    private PhoneNumber(string value) => Value = value;

    public string Value { get; }

    public static Result<PhoneNumber> Create(string? raw)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > MaxRawLength)
        {
            return Invalid;
        }

        var s = Normalize(raw);

        if (s.StartsWith("+98", StringComparison.Ordinal))
        {
            s = "0" + s[3..];
        }
        else if (s.StartsWith("0098", StringComparison.Ordinal))
        {
            s = "0" + s[4..];
        }
        else if (s.Length == 12 && s.StartsWith("98", StringComparison.Ordinal))
        {
            s = "0" + s[2..];
        }

        return CanonicalPattern().IsMatch(s) ? new PhoneNumber(s) : Invalid;
    }

    /// <summary>Masked on purpose, so a phone number that is logged by accident stays private.</summary>
    public override string ToString() => $"{Value[..4]}***{Value[^4..]}";

    private static string Normalize(string raw)
    {
        var trimmed = raw.Trim(' ');
        var sb = new StringBuilder(trimmed.Length);
        foreach (var c in trimmed)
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

    // \z, not $: "$" would accept a trailing newline.
    [GeneratedRegex(@"^09[0-9]{9}\z")]
    private static partial Regex CanonicalPattern();
}
