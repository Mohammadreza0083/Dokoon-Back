using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Domain.Otp;

public static class OtpErrors
{
    public static readonly Error Invalid = new("OTP_INVALID", "The code is wrong or no longer valid.", ErrorKind.Validation);
    public static readonly Error Expired = new("OTP_EXPIRED", "The code has expired. Request a new one.", ErrorKind.Validation);
    public static readonly Error TooManyAttempts = new("OTP_TOO_MANY_ATTEMPTS", "Too many wrong codes. Request a new one.", ErrorKind.RateLimited);
    public static readonly Error ResendTooSoon = new("RATE_LIMITED", "Wait before requesting another code.", ErrorKind.RateLimited);
    public static readonly Error Throttled = new("RATE_LIMITED", "Too many codes were requested. Try again later.", ErrorKind.RateLimited);
}
