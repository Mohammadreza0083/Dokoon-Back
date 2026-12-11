// TDD skeleton (E5)
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

internal sealed class StepUpOtp : IStepUpOtp
{
    public Task<Result<StepUpChallenge>> RequestAsync(Guid userId, OtpPurpose purpose, string? clientIp, string? deviceId, CancellationToken ct)
        => throw new NotImplementedException();

    public Task<Result> ConfirmAsync(Guid userId, OtpPurpose purpose, string code, CancellationToken ct)
        => throw new NotImplementedException();
}
