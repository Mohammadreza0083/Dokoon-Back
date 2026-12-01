namespace Dokoon.Modules.Identity.Domain.Otp;

/// <summary>One-way, salted hash of an OTP code. The plain code is never stored.</summary>
public interface IOtpHasher
{
    /// <summary>Returns a self-describing hash that embeds its own random salt.</summary>
    string Hash(string code);

    /// <summary>Constant-time comparison of <paramref name="code"/> with <paramref name="hash"/>.</summary>
    bool Verify(string code, string hash);
}
