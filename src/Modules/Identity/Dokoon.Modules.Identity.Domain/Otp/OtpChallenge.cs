using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Domain.Otp;

/// <summary>
/// One SMS code sent to one phone. Attempts are reserved atomically by the infrastructure before a code
/// is compared (see IOtpAttemptGate), so a failed command that rolls back still counts the attempt.
/// </summary>
public sealed class OtpChallenge : AggregateRoot<Guid>
{
    private OtpChallenge() { }

    /// <summary>SignIn for the login code; ShebaChange for a step-up code. Old rows default to SignIn.</summary>
    public OtpPurpose Purpose { get; private set; }

    public static OtpChallenge Issue(PhoneNumber phone, string codeHash, string? clientIp, string? deviceId, DateTimeOffset now, OtpPurpose purpose)
    {
        ArgumentNullException.ThrowIfNull(phone);
        ArgumentException.ThrowIfNullOrEmpty(codeHash);

        return new OtpChallenge
        {
            Id = Ids.New(),
            Phone = phone.Value,
            CodeHash = codeHash,
            ClientIp = clientIp,
            DeviceId = deviceId,
            CreatedAt = now,
            ExpiresAt = now + OtpPolicy.Lifetime,
            Purpose = purpose,
        };
    }

    public string Phone { get; private set; } = string.Empty;
    public string CodeHash { get; private set; } = string.Empty;
    public string? ClientIp { get; private set; }
    public string? DeviceId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset? ConsumedAt { get; private set; }

    /// <summary>Sign-in keeps its historical signature; it always issues a SignIn challenge.</summary>
    public static OtpChallenge Issue(PhoneNumber phone, string codeHash, string? clientIp, string? deviceId, DateTimeOffset now)
        => Issue(phone, codeHash, clientIp, deviceId, now, OtpPurpose.SignIn);

    /// <summary>Whether a code may still be tried: not consumed, not expired, attempts left.</summary>
    public Result EnsureCanBeTried(DateTimeOffset now)
    {
        var usable = EnsureUsable(now);
        if (usable.IsFailure)
        {
            return usable;
        }

        return Attempts >= OtpPolicy.MaxAttempts ? OtpErrors.TooManyAttempts : Result.Success();
    }

    /// <summary>Marks the challenge as used, so the same code never signs in twice.</summary>
    public Result Consume(DateTimeOffset now)
    {
        var usable = EnsureUsable(now);
        if (usable.IsFailure)
        {
            return usable;
        }

        ConsumedAt = now;
        return Result.Success();
    }

    /// <summary>E3 T5: raises <see cref="OtpSmsRequested"/> once; the outbox delivers it after commit.</summary>
    public void RequestSms(string protectedCode, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedCode);
        if (!DomainEvents.OfType<OtpSmsRequested>().Any())
        {
            Raise(new OtpSmsRequested(Ids.New(), now, Id, Phone, protectedCode));
        }
    }

    public bool CanResend(DateTimeOffset now) => now >= CreatedAt + OtpPolicy.ResendAfter;

    private Result EnsureUsable(DateTimeOffset now)
    {
        if (ConsumedAt is not null)
        {
            return OtpErrors.Invalid;
        }

        return now >= ExpiresAt ? OtpErrors.Expired : Result.Success();
    }
}
