using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Application.Checkout;
using Dokoon.Modules.Promotions.Contracts;

namespace Dokoon.Modules.Ordering.Tests.Application;

public sealed class QuoteCheckoutHandlerTests
{
    private readonly IRestaurantCatalog _catalog = Substitute.For<IRestaurantCatalog>();
    private readonly ICustomerAddressQuery _addresses = Substitute.For<ICustomerAddressQuery>();
    private readonly IServiceAreaQuery _areas = Substitute.For<IServiceAreaQuery>();
    private readonly IPaymentAvailability _payment = Substitute.For<IPaymentAvailability>();
    private readonly IPromoEvaluator _promo = Substitute.For<IPromoEvaluator>();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("unknown restaurant", "NOT_FOUND")]
    [InlineData("closed", "RESTAURANT_CLOSED")]
    [InlineData("address", "ADDRESS_INVALID")]
    [InlineData("city", "OUT_OF_ZONE")]
    [InlineData("radius", "OUT_OF_ZONE")]
    [InlineData("wrong food", "ITEM_UNAVAILABLE")]
    public async Task Invalid_checkout_preconditions_stop_before_later_work(string failAt, string code)
    {
        var query = Arrange(failAt);

        var result = await HandleAsync(query);

        result.Error.Code.ShouldBe(code);
        if (failAt is "unknown restaurant" or "closed")
            await _addresses.DidNotReceiveWithAnyArgs().GetOwnedAsync(default, default, Ct);
        if (failAt is not "wrong food")
            await _catalog.DidNotReceiveWithAnyArgs().FoodsForCheckoutAsync([], Ct);
        await _promo.DidNotReceiveWithAnyArgs().EvaluateAsync(default, Arg.Any<PromoContext>(), Ct);
    }

    [Fact]
    public async Task Delivery_becomes_unavailable_but_pickup_stays_in_the_quote()
    {
        var query = Arrange();
        var restaurant = await _catalog.GetForCheckoutAsync(query.Draft.RestaurantId, Ct);
        _catalog.GetForCheckoutAsync(query.Draft.RestaurantId, Ct)
            .Returns(restaurant! with { DeliveryAvailable = false, DefaultCourier = "own" });
        query = query with { Draft = query.Draft with { FulfillmentType = "DELIVERY" } };

        var result = (await HandleAsync(query)).Value.ToDto();

        var delivery = result.FulfillmentOptions.Single(option => option.FulfillmentType == "DELIVERY");
        delivery.Available.ShouldBeFalse();
        delivery.UnavailableCode.ShouldBe("DELIVERY_UNAVAILABLE");
        var pickup = result.FulfillmentOptions.Single(option => option.FulfillmentType == "PICKUP");
        pickup.Available.ShouldBeTrue();
        pickup.DeliveryFee.ShouldBe(0);
        pickup.Total.ShouldBe(100_000);
    }

    [Theory]
    [InlineData("Sara", "09121234567", true)]
    [InlineData("Sara", "\u06F0\u06F9\u06F1\u06F2\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7", true)]
    [InlineData("S", "09121234567", false)]
    [InlineData("Sara", "12", false)]
    public async Task Other_recipient_needs_a_valid_name_and_phone(string name, string phone, bool valid)
    {
        var query = Arrange();
        query = query with { Draft = query.Draft with { Recipient = new("other", name, phone) } };

        (await HandleAsync(query)).IsSuccess.ShouldBe(valid);
    }

    [Fact]
    public async Task Pickup_does_not_read_the_supplied_address()
    {
        var query = Arrange();
        query = query with { Draft = query.Draft with { Fulfillment = "pickup" } };

        (await HandleAsync(query)).Value.Cart.DeliveryFee.ShouldBe(0L);
        await _addresses.DidNotReceiveWithAnyArgs().GetOwnedAsync(default, default, Ct);
    }

    [Fact]
    public async Task Quote_uses_the_discounted_snapshot_price()
    {
        var query = Arrange();

        var quote = (await HandleAsync(query)).Value;

        quote.Cart.Lines.Single().UnitPrice.ShouldBe(100_000L);
        quote.Cart.ItemsTotal.ShouldBe(100_000L);
        quote.Cart.Total.ShouldBe(120_000L);
    }

    [Theory]
    [InlineData("loghmechi", 7_000)]
    [InlineData("own", 20_000)]
    public async Task Distance_tiers_replace_the_fee_of_a_dokoon_delivery_only(string courier, long fee)
    {
        var query = Arrange();
        var restaurant = await _catalog.GetForCheckoutAsync(query.Draft.RestaurantId, Ct);
        _catalog.GetForCheckoutAsync(query.Draft.RestaurantId, Ct)
            .Returns(restaurant! with { DefaultCourier = courier, CourierFeeTiers = [new(1, 7_000), new(null, 9_000)] });

        (await HandleAsync(query)).Value.Cart.DeliveryFee.ShouldBe(fee);
    }

    [Fact]
    public async Task Quote_omits_the_discount_if_its_state_cannot_be_saved()
    {
        var query = Arrange();
        query = query with { Draft = query.Draft with { PromoCode = "VALID" } };
        _promo.EvaluateAsync("VALID", Arg.Any<PromoContext>(), Ct)
            .Returns(new PromoEvaluation("ok", null, 30_000, Ids.New()));
        var promoQuotes = Substitute.For<IPromoQuoteState>();
        promoQuotes.TryRememberAsync(query.UserId, query.Draft.RestaurantId, "VALID", 30_000, Ct).Returns(false);
        var handler = new QuoteCheckoutHandler(_catalog, _addresses, _areas, _payment, _promo, promoQuotes: promoQuotes);

        var quote = (await handler.Handle(query, Ct)).Value;

        quote.Promo.ShouldBe(new PromotionQuote("err", "PROMO_INVALID", 0));
        quote.Cart.Discount.ShouldBe(0);
        quote.Cart.Total.ShouldBe(120_000);
    }

    [Theory]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void Note_limit_is_checked_by_the_validator(int length, bool valid)
    {
        var query = Arrange();
        query = query with { Draft = query.Draft with { Note = new string('x', length) } };

        new QuoteCheckoutQueryValidator().Validate(query).IsValid.ShouldBe(valid);
    }

    [Theory]
    [InlineData("loghmechi", null, 100_000L)]
    [InlineData("own", 20_000L, 120_000L)]
    public async Task A_guest_sees_the_delivery_fee_only_when_it_does_not_depend_on_the_address(string courier, long? fee, long total)
    {
        var query = await ArrangeGuestAsync(courier);

        var result = (await HandleAsync(query)).Value.ToDto();

        result.ItemsTotal.ShouldBe(100_000);
        result.DeliveryFee.ShouldBe(fee);
        result.Total.ShouldBe(total);
        var delivery = result.FulfillmentOptions.Single(option => option.FulfillmentType == "DELIVERY");
        delivery.DeliveryFee.ShouldBe(fee);
        delivery.Total.ShouldBe(total);
        result.FulfillmentOptions.Single(option => option.FulfillmentType == "PICKUP").DeliveryFee.ShouldBe(0);
        await _addresses.DidNotReceiveWithAnyArgs().GetOwnedAsync(default, default, Ct);
    }

    [Fact]
    public async Task A_guest_promo_code_is_never_evaluated()
    {
        var query = await ArrangeGuestAsync("loghmechi");
        query = query with { Draft = query.Draft with { PromoCode = "WELCOME" } };

        var quote = (await HandleAsync(query)).Value;

        quote.Promo.ShouldBe(new PromotionQuote("err", "PROMO_SIGN_IN_REQUIRED", 0));
        await _promo.DidNotReceiveWithAnyArgs().EvaluateAsync(default, Arg.Any<PromoContext>(), Ct);
    }

    [Fact]
    public async Task A_guest_quote_is_not_stored_and_has_no_id()
    {
        var query = await ArrangeGuestAsync("loghmechi");
        query = query with { Draft = query.Draft with { PromoCode = "WELCOME" } };
        var quotes = Substitute.For<ICheckoutQuoteStore>();
        var promoQuotes = Substitute.For<IPromoQuoteState>();

        var result = await new QuoteCheckoutHandler(_catalog, _addresses, _areas, _payment, _promo, promoQuotes: promoQuotes,
            checkoutQuotes: quotes).Handle(query, Ct);

        result.Value.QuoteId.ShouldBeNull();
        quotes.ReceivedCalls().ShouldBeEmpty();
        promoQuotes.ReceivedCalls().ShouldBeEmpty();
    }

    private async Task<QuoteCheckoutQuery> ArrangeGuestAsync(string courier)
    {
        var query = Arrange();
        var restaurant = await _catalog.GetForCheckoutAsync(query.Draft.RestaurantId, Ct);
        _catalog.GetForCheckoutAsync(query.Draft.RestaurantId, Ct).Returns(restaurant! with { DefaultCourier = courier });
        _promo.ClearReceivedCalls();
        return new QuoteCheckoutQuery(Guid.Empty, query.Draft with { AddressId = Guid.Empty });
    }

    private ValueTask<Result<CheckoutQuote>> HandleAsync(QuoteCheckoutQuery query)
        => new QuoteCheckoutHandler(_catalog, _addresses, _areas, _payment, _promo).Handle(query, Ct);

    private QuoteCheckoutQuery Arrange(string? failAt = null)
    {
        var query = new QuoteCheckoutQuery(Ids.New(), new(Ids.New(), Ids.New(), [new(Ids.New(), 1, [])], "cash"));
        var draft = query.Draft;
        var city = Ids.New();
        var location = GeoPoint.Create(35, 51).Value;
        var food = new FoodCheckoutSnapshot(draft.Lines[0].FoodId,
            failAt == "wrong food" ? Ids.New() : draft.RestaurantId, "Pizza", 120_000, 100_000, true, []);
        var restaurant = new RestaurantCheckoutSnapshot(draft.RestaurantId, city, location, failAt != "closed",
            true, true, 20_000, 0, 20, 30, 0);
        var address = new CustomerAddressSnapshot(draft.AddressId, "Home", "Main street 1", null, null,
            location, "Sara", "09121234567", city);
        _catalog.GetForCheckoutAsync(draft.RestaurantId, Ct).Returns(failAt == "unknown restaurant" ? null : restaurant);
        _addresses.GetOwnedAsync(draft.AddressId, query.UserId, Ct).Returns(failAt == "address" ? null : address);
        _areas.CityAtAsync(location, Ct).Returns(failAt == "city" ? Ids.New() : city);
        _catalog.DeliversToAsync(draft.RestaurantId, location, Ct).Returns(failAt != "radius");
        _catalog.FoodsForCheckoutAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(food.Id)), Ct)
            .Returns(new[] { food });
        _promo.EvaluateAsync(null, new PromoContext(query.UserId, restaurant.Id, city, 100_000, false), Ct).Returns(new PromoEvaluation("none", null, 0, null));
        return query;
    }
}
