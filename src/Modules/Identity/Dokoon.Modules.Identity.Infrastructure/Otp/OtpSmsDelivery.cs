using System.Security.Cryptography;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.SharedKernel;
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

    private readonly ITimeLimitedDataProtector _protector = protection.CreateProtector(Purpose).ToTimeLimitedDataProtector();

    public string Protect(string code) => _protector.Protect(code, clock.GetUtcNow() + OtpPolicy.Lifetime);

    public string? Unprotect(string protectedCode)
    {
        try
        {
            var code = _protector.Unprotect(protectedCode, out var expiry);
            return expiry > clock.GetUtcNow() ? code : null;
        }
        catch (Exception error) when (error is CryptographicException or FormatException)
        {
            return null;
        }
    }
}

/// <summary>
/// Sends the code of an <see cref="OtpSmsRequested"/> after commit. A code that no longer unprotects (expired)
/// is dropped with a warning: retrying cannot help and the user simply asks again. Provider failures throw,
/// so Hangfire retries. Never logs the phone or the code.
/// </summary>
public sealed partial class OtpSmsConsumer(ISmsSender sms, IOtpCodeProtector protector, ILogger<OtpSmsConsumer> logger)
    : IIntegrationEventConsumer<OtpSmsRequested>
{
    public async Task HandleAsync(OtpSmsRequested integrationEvent, CancellationToken ct)
    {
        var phone = PhoneNumber.Create(integrationEvent.Phone);
        var code = protector.Unprotect(integrationEvent.ProtectedCode);
        if (code is null || phone.IsFailure)
        {
            LogSkipped(logger);
            return;
        }

        await sms.SendOtpAsync(phone.Value, code, ct);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "An expired or invalid OTP delivery was discarded")]
    private static partial void LogSkipped(ILogger logger);
}
