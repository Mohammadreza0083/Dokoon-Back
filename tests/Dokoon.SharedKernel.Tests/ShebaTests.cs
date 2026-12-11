namespace Dokoon.SharedKernel.Tests;

public sealed class ShebaTests
{
    // Synthetic 22-digit account body. Appending 1827 and check digits 89 produces remainder 1 modulo 97.
    private const string Valid = "IR890000000000000012344567";
    private const string Masked = "IR89 **** **** **** **** 4567";

    [Theory]
    [InlineData(Valid)]
    [InlineData("890000000000000012344567")]
    [InlineData("ir89 0000-0000 0000-0012 3445 67")]
    [InlineData("IR\u06F8\u06F90000000000000012344567")]
    [InlineData("IR\u0668\u06690000000000000012344567")]
    public void Create_normalizes_valid_accounts(string raw)
    {
        var result = Sheba.Create(raw);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Value.ShouldBe(Valid);
    }

    [Theory]
    [InlineData("IR890000000000000012344568")]
    [InlineData("IR89000000000000001234456")]
    [InlineData("IR890000000000000012344567A")]
    [InlineData("DE890000000000000012344567")]
    public void Create_rejects_invalid_accounts(string raw)
    {
        var result = Sheba.Create(raw);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("SHEBA_INVALID");
    }

    [Fact]
    public void String_representation_exposes_only_the_mask()
    {
        var account = Sheba.Create(Valid).Value;

        account.Masked.ShouldBe(Masked);
        account.ToString().ShouldBe(Masked);
    }
}
