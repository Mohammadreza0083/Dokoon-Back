using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>
/// Skeleton for the real provider. The provider is an owner decision, so nothing is sent yet:
/// failing loudly beats silently dropping every login code.
/// </summary>
public sealed class KavenegarSmsSender : ISmsSender
{
    public Task SendOtpAsync(PhoneNumber phone, string code, CancellationToken ct)
        => throw new NotSupportedException("The SMS provider integration is not implemented yet.");
}
