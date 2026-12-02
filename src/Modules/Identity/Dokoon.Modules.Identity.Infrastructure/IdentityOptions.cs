using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Infrastructure;

/// <summary>Section "Identity". Validated at start-up (fail-closed).</summary>
public sealed class IdentityOptions
{
    public const string Section = "Identity";
    public const string FakeSmsProvider = "Fake";
    public const string KavenegarSmsProvider = "Kavenegar";

    /// <summary>Fixed OTP code for Development/Staging only. Must be empty in Production, or start-up fails.</summary>
    public string? FixedOtpCode { get; set; }

    /// <summary>"Fake" outside Production; the real provider is an owner decision (B-11 is blocked-by-decision).</summary>
    public string SmsProvider { get; set; } = FakeSmsProvider;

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
