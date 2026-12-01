using Dokoon.Modules.Identity.Domain.Otp;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>HMAC-SHA256 with a random 16-byte salt per code; compared with FixedTimeEquals.</summary>
public sealed class OtpHasher : IOtpHasher
{
    public string Hash(string code) => throw new NotImplementedException("B-11");
    public bool Verify(string code, string hash) => throw new NotImplementedException("B-11");
}
