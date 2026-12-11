// TDD skeleton (E5)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Contracts;

public enum OtpPurpose { SignIn, ShebaChange }

public sealed record StepUpChallenge(int ResendAfterSec, int CodeLength);

public interface IStepUpOtp
{
    Task<Result<StepUpChallenge>> RequestAsync(Guid userId, OtpPurpose purpose, string? clientIp, string? deviceId, CancellationToken ct);
    Task<Result> ConfirmAsync(Guid userId, OtpPurpose purpose, string code, CancellationToken ct);
}
