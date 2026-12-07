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

    /// <summary>Primary SMS provider: Fake in Development/Staging, Kavenegar or SmsIr.</summary>
    public string SmsProvider { get; set; } = FakeSmsProvider;

    /// <summary>
    /// Optional second provider, tried when the first fails (owner decision 10: Kavenegar first, sms.ir second).
    /// Must differ from <see cref="SmsProvider"/>, must not be Fake outside Development and Staging, and needs
    /// its own key and template (fail-closed). E3 T5: validated by the implementation.
    /// </summary>
    public string? SmsFallbackProvider { get; set; }

    public SmsOptions Sms { get; set; } = new();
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

        if (options.Sms.AndroidAppHash is { Length: > 0 } hash &&
            (hash.Length != 11 || !hash.All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '/')))
        {
            yield return "Identity:Sms:AndroidAppHash must be exactly 11 characters from [A-Za-z0-9+/]";
        }

        foreach (var failure in ValidateProvider(options.SmsProvider, options))
        {
            yield return failure;
        }

        if (!string.IsNullOrWhiteSpace(options.SmsFallbackProvider))
        {
            if (string.Equals(options.SmsProvider, options.SmsFallbackProvider, StringComparison.Ordinal))
            {
                yield return "The SMS fallback must differ from the primary provider";
            }

            foreach (var failure in ValidateProvider(options.SmsFallbackProvider, options))
            {
                yield return failure;
            }
        }
    }

    private IEnumerable<string> ValidateProvider(string provider, IdentityOptions options)
    {
        switch (provider)
        {
            case IdentityOptions.FakeSmsProvider:
                if (!IdentityOptions.FixedCodeAllowed(environment))
                {
                    yield return "Identity:SmsProvider and Identity:SmsFallbackProvider allow Fake only in Development and Staging";
                }
                break;
            case IdentityOptions.KavenegarSmsProvider:
                if (!IsConfigured(options.Kavenegar.ApiKey) || !IsConfigured(options.Kavenegar.Template) ||
                    !IsHttpsOrigin(options.Kavenegar.BaseUrl))
                {
                    yield return "Kavenegar requires an API key, a template and an HTTPS origin";
                }
                break;
            case IdentityOptions.SmsIrSmsProvider:
                if (!IsConfigured(options.SmsIr.ApiKey) || !IsConfigured(options.SmsIr.ParameterName) ||
                    options.SmsIr.TemplateId is not > 0 || !IsHttpsOrigin(options.SmsIr.BaseUrl))
                {
                    yield return "SmsIr requires an API key, a positive template ID, a parameter name and an HTTPS origin";
                }
                if (!string.IsNullOrEmpty(options.Sms.AndroidAppHash) &&
                    (!IsConfigured(options.SmsIr.AppHashParameterName) ||
                        string.Equals(options.SmsIr.ParameterName, options.SmsIr.AppHashParameterName, StringComparison.OrdinalIgnoreCase)))
                {
                    yield return "Identity:SmsIr:AppHashParameterName must name a separate template parameter";
                }
                break;
            default:
                yield return "The SMS provider is unknown";
                break;
        }
    }

    private static bool IsConfigured(string? value) => !string.IsNullOrWhiteSpace(value) && value != "CHANGE_ME";

    private static bool IsHttpsOrigin(string value)
        => Uri.TryCreate(value, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps &&
            url.UserInfo.Length == 0 && url.Query.Length == 0 && url.Fragment.Length == 0 && url.AbsolutePath == "/";

    private static bool IsFourAsciiDigits(string value) => value.Length == 4 && value.All(char.IsAsciiDigit);
}
