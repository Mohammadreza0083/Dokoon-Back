// B-11 stub: delete this pragma together with the NotImplementedException bodies.
#pragma warning disable CS9113
using Dokoon.Modules.Identity.Application.Abstractions;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>Uniform digits from RandomNumberGenerator, OtpPolicy.CodeLength long, leading zeros kept.</summary>
public sealed class RandomOtpCodeGenerator : IOtpCodeGenerator
{
    public string Next() => throw new NotImplementedException("B-11");
}

/// <summary>Always the configured code (for example 1234). Registered only in Development and Staging.</summary>
public sealed class FixedOtpCodeGenerator(string code) : IOtpCodeGenerator
{
    public string Next() => throw new NotImplementedException("B-11");
}
