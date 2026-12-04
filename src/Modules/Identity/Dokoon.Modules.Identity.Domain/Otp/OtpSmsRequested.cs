using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Domain.Otp;

/// <summary>
/// Raised by <see cref="OtpChallenge.RequestSms"/> inside the OTP request transaction and stored in the
/// Identity outbox; the SMS leaves only after commit. <see cref="ProtectedCode"/> is the code encrypted with
/// Data Protection (time-limited to the OTP lifetime), never the plain code.
/// </summary>
public sealed record OtpSmsRequested(Guid EventId, DateTimeOffset OccurredAt, Guid ChallengeId, string Phone, string ProtectedCode) : IDomainEvent
{
    public override string ToString() => $"OtpSmsRequested {{ EventId = {EventId}, ChallengeId = {ChallengeId} }}";
}
