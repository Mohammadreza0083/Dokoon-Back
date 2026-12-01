using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.VerifyOtp;

public sealed record VerifyOtpCommand(string Phone, string Code, string? DeviceId) : ICommand<Result<OtpVerified>>;

/// <summary>Proof that the caller owns the phone. B-12 turns it into a session.</summary>
public sealed record OtpVerified(string Phone);
