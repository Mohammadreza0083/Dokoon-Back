namespace Dokoon.SharedKernel.Tests;

public sealed class NationalIdTests
{
    private const string Valid = "1234567891";

    [Theory]
    [InlineData(Valid)]
    [InlineData("\u06F1234567891")]
    [InlineData("\u0661234567891")]
    public void Create_normalizes_valid_ids(string raw)
    {
        var result = NationalId.Create(raw);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Value.ShouldBe(Valid);
    }

    [Theory]
    [InlineData("1234567892")]
    [InlineData("1111111111")]
    [InlineData("0000000000")]
    [InlineData("123456789")]
    public void Create_rejects_invalid_ids(string raw)
    {
        var result = NationalId.Create(raw);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("NATIONAL_ID_INVALID");
    }

    [Fact]
    public void String_representation_exposes_only_the_mask()
    {
        var id = NationalId.Create(Valid).Value;

        id.Masked.ShouldBe("******7891");
        id.ToString().ShouldBe(id.Masked);
    }
}
