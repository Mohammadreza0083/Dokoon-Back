using Dokoon.Modules.Identity.Domain.Otp;

namespace Dokoon.Modules.Identity.Application.VerifyOtp;

/// <summary>Codes arrive typed on Persian or Arabic keyboards; they are folded to ASCII before comparing.</summary>
internal static class OtpDigits
{
    public static bool IsValidCode(string? code)
        => code is not null && code.Length == OtpPolicy.CodeLength && code.All(c => ToAscii(c) is >= '0' and <= '9');

    public static string Normalize(string code) => string.Create(code.Length, code, static (span, source) =>
    {
        for (var i = 0; i < span.Length; i++)
        {
            span[i] = ToAscii(source[i]);
        }
    });

    private static char ToAscii(char c) => c switch
    {
        >= '\u06F0' and <= '\u06F9' => (char)('0' + (c - '\u06F0')),
        >= '\u0660' and <= '\u0669' => (char)('0' + (c - '\u0660')),
        _ => c,
    };
}
