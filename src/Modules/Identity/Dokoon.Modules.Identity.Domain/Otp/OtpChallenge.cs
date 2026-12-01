using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Domain.Otp;

/// <summary>
/// One SMS code sent to one phone. Attempts are reserved atomically by the infrastructure before a code
/// is compared (see IOtpAttemptGate), so a failed command that rolls back still counts the attempt.
/// </summary>
public sealed class OtpChallenge : AggregateRoot<Guid>
{
    private OtpChallenge() { }

    public string Phone { get; private set; } = string.Empty;
    public string CodeHash { get; private set; } = string.Empty;
    public string? ClientIp { get; private set; }
    public string? DeviceId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset? ConsumedAt { get; private set; }

    public static OtpChallenge Issue(PhoneNumber phone, string codeHash, string? clientIp, string? deviceId, DateTimeOffset now)
        => throw new NotImplementedException("B-11");

    /// <summary>Whether a code may still be tried: not consumed, not expired, attempts left.</summary>
    public Result EnsureCanBeTried(DateTimeOffset now) => throw new NotImplementedException("B-11");

    /// <summary>Marks the challenge as used, so the same code never signs in twice.</summary>
    public Result Consume(DateTimeOffset now) => throw new NotImplementedException("B-11");

    public bool CanResend(DateTimeOffset now) => throw new NotImplementedException("B-11");
}
