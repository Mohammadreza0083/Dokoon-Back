using Dokoon.Modules.Identity.Infrastructure.Otp;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Infrastructure;

/// <summary>Section "Identity". Validated at start-up (fail-closed).</summary>
public sealed class IdentityOptions
{
    public const string Section = "Identity";
    public const string FakeSmsProvider = "Fake";
    public const string KavenegarSmsProvider = "Kavenegar";
    public const string SmsIrSmsProvider = "SmsIr";

    /// <summary>
    /// Server-side key of the token hashes, base64 of at least 32 random bytes. Required in every environment.
    /// Rotating it signs everybody out, because stored hashes stop matching.
    /// </summary>
    public string? TokenHashKey { get; set; }

    /// <summary>Fixed OTP code for Development/Staging only. Must be empty in Production, or start-up fails.</summary>
    public string? FixedOtpCode { get; set; }

    /// <summary>"Fake" outside Production; the real provider is an owner decision (B-11 is blocked-by-decision).</summary>
    public string SmsProvider { get; set; } = FakeSmsProvider;

    /// <summary>
    /// Optional second provider, tried when the first fails (owner decision 10: Kavenegar first, sms.ir second).
    /// Must differ from <see cref="SmsProvider"/>, must not be Fake outside Development and Staging, and needs
    /// its own key and template (fail-closed). E3 T5: validated by the implementation.
    /// </summary>
    public string? SmsFallbackProvider { get; set; }

    public KavenegarOptions Kavenegar { get; set; } = new();
    public SmsIrOptions SmsIr { get; set; } = new();

    public const int MinTokenHashKeyBytes = 32;

    /// <returns>The key bytes, or null when the value is missing, not base64 or shorter than 32 bytes.</returns>
    public static byte[]? DecodeTokenHashKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        Span<byte> buffer = new byte[value.Length];
        return Convert.TryFromBase64String(value, buffer, out var written) && written >= MinTokenHashKeyBytes
            ? buffer[..written].ToArray()
            : null;
    }

    internal static bool FixedCodeAllowed(IHostEnvironment environment) => environment.IsDevelopment() || environment.IsStaging();
}

internal sealed class IdentityOptionsValidator(IHostEnvironment environment) : IValidateOptions<IdentityOptions>
{
    public ValidateOptionsResult Validate(string? name, IdentityOptions options)
    {
        var failures = Failures(options).ToList();
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    // Never includes the values: a fixed code or a provider secret must not reach a log.
    private IEnumerable<string> Failures(IdentityOptions options)
    {
        // Required everywhere, development included: a weak or shared key would make stolen hashes usable.
        if (IdentityOptions.DecodeTokenHashKey(options.TokenHashKey) is null)
        {
            yield return "Identity:TokenHashKey is required and must be base64 of at least 32 bytes";
        }

        if (!string.IsNullOrWhiteSpace(options.FixedOtpCode))
        {
            if (!IdentityOptions.FixedCodeAllowed(environment))
            {
                yield return "Identity:FixedOtpCode is allowed only in Development and Staging";
            }

            if (!IsFourAsciiDigits(options.FixedOtpCode))
            {
                yield return "Identity:FixedOtpCode must be exactly 4 digits";
            }
        }

        if (options.SmsProvider is not (IdentityOptions.FakeSmsProvider or IdentityOptions.KavenegarSmsProvider))
        {
            yield return "Identity:SmsProvider is not a known provider";
        }
        else if (options.SmsProvider == IdentityOptions.FakeSmsProvider && !IdentityOptions.FixedCodeAllowed(environment))
        {
            yield return "Identity:SmsProvider must not be Fake outside Development and Staging";
        }
    }

    private static bool IsFourAsciiDigits(string value) => value.Length == 4 && value.All(char.IsAsciiDigit);
}
