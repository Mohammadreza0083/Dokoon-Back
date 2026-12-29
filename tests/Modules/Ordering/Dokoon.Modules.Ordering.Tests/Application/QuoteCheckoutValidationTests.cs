using Dokoon.Modules.Ordering.Application.Checkout;

namespace Dokoon.Modules.Ordering.Tests.Application;

public sealed class QuoteCheckoutValidationTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(200, true)]
    public void A_cart_needs_a_line_and_has_no_upper_limit(int count, bool valid)
    {
        var lines = Enumerable.Range(0, count).Select(_ => new CheckoutLine(Ids.New(), 1, [])).ToArray();

        IsValid(ValidDraft() with { Lines = lines }).ShouldBe(valid);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(500, true)]
    public void Quantity_only_has_to_be_positive(int quantity, bool valid)
        => IsValid(ValidDraft() with { Lines = [new CheckoutLine(Ids.New(), quantity, [])] }).ShouldBe(valid);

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

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Only_a_guest_may_ask_for_a_delivery_price_without_an_address(bool guest, bool valid)
        => new QuoteCheckoutQueryValidator()
            .Validate(new QuoteCheckoutQuery(guest ? Guid.Empty : Ids.New(), ValidDraft() with { AddressId = Guid.Empty }))
            .IsValid.ShouldBe(valid);

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void A_guest_cart_has_a_line_limit(int count, bool valid)
    {
        var lines = Enumerable.Range(0, count).Select(_ => new CheckoutLine(Ids.New(), 1, [])).ToArray();

        new QuoteCheckoutQueryValidator().Validate(new QuoteCheckoutQuery(Guid.Empty, ValidDraft() with { Lines = lines }))
            .IsValid.ShouldBe(valid);
    }

    private static CheckoutDraft ValidDraft()
        => new(Ids.New(), Ids.New(), [new CheckoutLine(Ids.New(), 1, [])], "cash");

    private static bool IsValid(CheckoutDraft draft)
        => new QuoteCheckoutQueryValidator().Validate(new QuoteCheckoutQuery(Ids.New(), draft)).IsValid;
}
