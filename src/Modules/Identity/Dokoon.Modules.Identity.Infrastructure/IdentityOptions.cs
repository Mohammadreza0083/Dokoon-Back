namespace Dokoon.Modules.Identity.Infrastructure;

/// <summary>Section "Identity". Validated at start-up (fail-closed).</summary>
public sealed class IdentityOptions
{
    /// <summary>Fixed OTP code for Development/Staging only. Must be empty in Production, or start-up fails.</summary>
    public string? FixedOtpCode { get; set; }

    /// <summary>"Fake" in Development; the real provider name is an owner decision (B-11 is blocked-by-decision).</summary>
    public string SmsProvider { get; set; } = "Fake";
}
