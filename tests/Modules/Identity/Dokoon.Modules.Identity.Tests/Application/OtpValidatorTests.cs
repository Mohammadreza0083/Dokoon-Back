using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Application.VerifyOtp;

namespace Dokoon.Modules.Identity.Tests.Application;

public sealed class OtpValidatorTests
{
    [Theory]
    [InlineData("09121234567", true)]
    [InlineData("", false)]
    [InlineData("0912123456709121234567091212345670912", false)]
    public void Request_phone_is_required_and_bounded(string phone, bool valid)
        => new RequestOtpCommandValidator().Validate(new RequestOtpCommand(phone, null, null)).IsValid.ShouldBe(valid);

    [Fact]
    public void Request_device_id_is_bounded()
        => new RequestOtpCommandValidator().Validate(new RequestOtpCommand("09121234567", null, new string('d', 129)))
            .IsValid.ShouldBeFalse();

    [Theory]
    [InlineData("4821", true)]
    [InlineData("\u06F4\u06F8\u06F2\u06F1", true)]
    [InlineData("\u0664\u0668\u0662\u0661", true)]
    [InlineData("482", false)]
    [InlineData("48210", false)]
    [InlineData("48a1", false)]
    [InlineData("", false)]
    public void Verify_code_has_exactly_four_digits(string code, bool valid)
        => new VerifyOtpCommandValidator().Validate(new VerifyOtpCommand("09121234567", code, null)).IsValid.ShouldBe(valid);
}
