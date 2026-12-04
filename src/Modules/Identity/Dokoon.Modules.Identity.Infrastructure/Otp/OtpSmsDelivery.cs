// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Otp;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>
/// Time-limited Data Protection with purpose <see cref="Purpose"/> and lifetime <see cref="OtpPolicy.Lifetime"/>.
/// Unprotect returns null for a tampered, foreign-purpose or expired value.
/// </summary>
public sealed class DataProtectionOtpCodeProtector(IDataProtectionProvider protection, TimeProvider clock) : IOtpCodeProtector
{
    public const string Purpose = "Dokoon.Identity.OtpSms.v1";

    public string Protect(string code) => throw new NotImplementedException();

    public string? Unprotect(string protectedCode) => throw new NotImplementedException();
}

/// <summary>
/// Sends the code of an <see cref="OtpSmsRequested"/> after commit. A code that no longer unprotects (expired)
/// is dropped with a warning: retrying cannot help and the user simply asks again. Provider failures throw,
/// so the outbox retries. Never logs the phone or the code.
/// </summary>
public sealed class OtpSmsConsumer(ISmsSender sms, IOtpCodeProtector protector, ILogger<OtpSmsConsumer> logger)
    : IIntegrationEventConsumer<OtpSmsRequested>
{
    public Task HandleAsync(OtpSmsRequested integrationEvent, CancellationToken ct) => throw new NotImplementedException();
}
