namespace Dokoon.SharedKernel.Tests;

public sealed class PhoneNumberTests
{
    [Theory]
    [InlineData("09123456789")]
    [InlineData("\u06F0\u06F9\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8\u06F9")]
    [InlineData("\u0660\u0669\u0661\u0662\u0663\u0664\u0665\u0666\u0667\u0668\u0669")]
    [InlineData("0912 345 6789")]
    [InlineData("0912-345-6789")]
    [InlineData(" 09123456789 ")]
    [InlineData("+989123456789")]
    [InlineData("00989123456789")]
    public void Create_normalizes_to_canonical_form(string raw)
    {
        var result = PhoneNumber.Create(raw);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Value.ShouldBe("09123456789");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0912345678")]
    [InlineData("091234567890")]
    [InlineData("08123456789")]
    [InlineData("09a23456789")]
    [InlineData("\uFF199123456789")]
    [InlineData("0912345678\n9")]
    public void Create_rejects_invalid_input(string? raw)
    {
        var result = PhoneNumber.Create(raw);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("PHONE_INVALID");
        result.Error.Kind.ShouldBe(ErrorKind.Validation);
        result.Error.Message.ShouldBe("The mobile number is invalid.");
    }

    [Fact]
    public void Create_rejects_oversized_input()
        => PhoneNumber.Create(new string('0', 33)).IsFailure.ShouldBeTrue();

    [Fact]
    public void Equal_after_normalization()
        => PhoneNumber.Create("\u06F0\u06F9\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8\u06F9").Value.ShouldBe(PhoneNumber.Create("09123456789").Value);

    [Fact]
    public void ToString_is_masked_so_accidental_logging_is_safe()
        => PhoneNumber.Create("09123456789").Value.ToString().ShouldBe("0912***6789");
}
