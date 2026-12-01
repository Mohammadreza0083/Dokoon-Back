using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.RequestOtp;

/// <param name="Phone">Raw input; normalized by PhoneNumber.Create.</param>
/// <param name="ClientIp">Taken from the connection by the endpoint, after trusted-proxy handling.</param>
/// <param name="DeviceId">Optional client device id, used for throttling.</param>
public sealed record RequestOtpCommand(string Phone, string? ClientIp, string? DeviceId) : ICommand<Result<OtpRequested>>;

public sealed record OtpRequested(int ResendAfterSec, int CodeLength);
