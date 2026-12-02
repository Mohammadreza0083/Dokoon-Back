using System.Security.Cryptography;
using System.Text;
using Dokoon.Modules.Identity.Domain.Otp;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>HMAC-SHA256 with a random 16-byte salt per code; compared with FixedTimeEquals.</summary>
public sealed class OtpHasher : IOtpHasher
{
    private const string Version = "v1";
    private const int SaltBytes = 16;

    public string Hash(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var mac = Compute(salt, code);
        return $"{Version}${Convert.ToBase64String(salt)}${Convert.ToBase64String(mac)}";
    }

    public bool Verify(string code, string hash)
    {
        if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(hash))
        {
            return false;
        }

        var parts = hash.Split('$');
        if (parts.Length != 3 || parts[0] != Version)
        {
            return false;
        }

        try
        {
            var salt = Convert.FromBase64String(parts[1]);
            var expected = Convert.FromBase64String(parts[2]);
            return salt.Length == SaltBytes && CryptographicOperations.FixedTimeEquals(Compute(salt, code), expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static byte[] Compute(byte[] salt, string code) => HMACSHA256.HashData(salt, Encoding.UTF8.GetBytes(code));
}
