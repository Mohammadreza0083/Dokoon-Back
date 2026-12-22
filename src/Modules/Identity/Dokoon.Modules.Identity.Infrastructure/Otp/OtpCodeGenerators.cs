using System.Security.Cryptography;
using System.Text;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Otp;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>Uniform digits from RandomNumberGenerator, OtpPolicy.CodeLength long, leading zeros kept.</summary>
public sealed class RandomOtpCodeGenerator : IOtpCodeGenerator
{
    public string Next() => Generate(OtpPolicy.CodeLength);
    public string NextAdminCode() => Generate(OtpPolicy.AdminWebCodeLength);

    private static string Generate(int digits)
    {
        var code = new StringBuilder(digits);
        for (var i = 0; i < digits; i++)
        {
            code.Append((char)('0' + RandomNumberGenerator.GetInt32(0, 10)));
        }

        return code.ToString();
    }
}

/// <summary>Always the configured code (for example 1234). Registered only in Development and Staging.</summary>
public sealed class FixedOtpCodeGenerator(string code) : IOtpCodeGenerator
{
    public string Next() => code;
    public string NextAdminCode() => code.PadLeft(OtpPolicy.AdminWebCodeLength, '0');
}
