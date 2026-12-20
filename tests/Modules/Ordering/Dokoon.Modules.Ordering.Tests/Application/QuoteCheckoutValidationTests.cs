using Dokoon.Modules.Ordering.Application.Checkout;

namespace Dokoon.Modules.Ordering.Tests.Application;

public sealed class QuoteCheckoutValidationTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void Line_count_must_be_between_1_and_30(int count, bool valid)
    {
        var lines = Enumerable.Range(0, count).Select(_ => new CheckoutLine(Ids.New(), 1, [])).ToArray();

        IsValid(ValidDraft() with { Lines = lines }).ShouldBe(valid);
    }

    [Theory]
    [InlineData("cash", true)]
    [InlineData("online", true)]
    [InlineData("card", false)]
    public void Payment_method_must_be_known(string method, bool valid)
        => IsValid(ValidDraft() with { PayMethod = method }).ShouldBe(valid);

    [Theory]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public void Other_recipient_name_has_a_60_character_limit(int length, bool valid)
        => IsValid(ValidDraft() with { Recipient = new RecipientDraft("other", new string('x', length), "09121234567") })
            .ShouldBe(valid);

    [Fact]
    public void Pickup_ignores_invalid_recipient_fields()
        => IsValid(ValidDraft() with
        {
            Fulfillment = "pickup",
            Recipient = new RecipientDraft("other", new string('x', 61), "invalid"),
        }).ShouldBeTrue();

    private static CheckoutDraft ValidDraft()
        => new(Ids.New(), Ids.New(), [new CheckoutLine(Ids.New(), 1, [])], "cash");

    private static bool IsValid(CheckoutDraft draft)
        => new QuoteCheckoutQueryValidator().Validate(new QuoteCheckoutQuery(Ids.New(), draft)).IsValid;
}
