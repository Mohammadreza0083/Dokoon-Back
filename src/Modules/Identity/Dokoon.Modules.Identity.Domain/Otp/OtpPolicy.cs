namespace Dokoon.Modules.Identity.Domain.Otp;

/// <summary>Fixed OTP rules from the design (section 8).</summary>
public static class OtpPolicy
{
    public const int CodeLength = 4;
    public const int AdminWebCodeLength = 6;
    public const int MaxAttempts = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan ResendAfter = TimeSpan.FromSeconds(60);

    /// <summary>Issued challenges allowed per phone, client address and device within <see cref="ThrottleWindow"/>.</summary>
    public const int MaxPerPhone = 5;
    public const int MaxPerIp = 20;
    public const int MaxPerDevice = 10;
    public static readonly TimeSpan ThrottleWindow = TimeSpan.FromHours(1);
}
