using System.Text.Json;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Application.Checkout;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Domain.Pricing;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Ordering.Tests.Application;

public sealed class PlaceOrderHandlerTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 15, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly IOrderCheckoutEvaluator _checkout = Substitute.For<IOrderCheckoutEvaluator>();
    private readonly IOrderPlacementWriter _orders = Substitute.For<IOrderPlacementWriter>();
    private readonly IAcceptDeadlinePolicy _deadline = Substitute.For<IAcceptDeadlinePolicy>();
    private readonly ICustomerContactQuery _customerContacts = Substitute.For<ICustomerContactQuery>();
    private readonly ICustomerOrderAccess _orderAccess = Substitute.For<ICustomerOrderAccess>();

    [Fact]
    public async Task A_blocked_customer_cannot_create_an_order()
    {
        var command = Arrange();
        _orderAccess.CanPlaceOrderAsync(command.UserId, Ct).Returns(false);

        var result = await HandleAsync(command);

        result.Error.Code.ShouldBe("CUSTOMER_BLOCKED");
        await _orders.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task A_stale_courier_quote_returns_a_replacement_before_writing_the_order()
    {
        var command = Arrange();
        var evaluated = (await _checkout.EvaluateAsync(command.UserId, command.Draft, Ct)).Value;
        command = command with { Draft = command.Draft with { FulfillmentType = "DELIVERY", QuoteId = "old" } };
        var current = evaluated.Quote with { DeliveryProvider = "LOGHMECHI" };
        _checkout.EvaluateAsync(command.UserId, command.Draft, Ct).Returns(Result<EvaluatedCheckout>.Success(evaluated with { Quote = current }));
        var store = Substitute.For<ICheckoutQuoteStore>();
        store.FindAsync(command.UserId, "old", Ct)
            .Returns(CheckoutQuoteVersion.From(command.Draft, current with { DeliveryProvider = "RESTAURANT" }));
        store.IssueAsync(command.UserId, command.Draft, current, Ct).Returns(Result<CheckoutQuote>.Success(current with { QuoteId = "fresh" }));
        var handler = new PlaceOrderHandler(_checkout, _orders, _deadline, new FakeTimeProvider(Now), _customerContacts,
            _orderAccess, checkoutQuotes: store);

        var result = await handler.Handle(command, Ct);

        result.Error.Code.ShouldBe("FULFILLMENT_CHANGED");
        var details = JsonSerializer.SerializeToElement(result.Error.Details, WebJson);
        var replacement = details.GetProperty("quote");
        replacement.GetProperty("deliveryProvider").GetString().ShouldBe("LOGHMECHI");
        replacement.GetProperty("quoteId").GetString().ShouldBe("fresh");
        await _orders.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Price_change_returns_the_current_line_price_and_does_not_write()
    {
        var command = Arrange(clientPrice: 90_000);

        var result = await HandleAsync(command);

        result.Error.Code.ShouldBe("PRICE_CHANGED");
        result.Error.Kind.ShouldBe(ErrorKind.Conflict);
        var details = JsonSerializer.SerializeToElement(result.Error.Details, WebJson);
        var line = details.GetProperty("lines").EnumerateArray().Single();
        line.GetProperty("foodId").GetGuid().ShouldBe(command.Draft.Lines[0].FoodId);
        line.GetProperty("unitPrice").GetInt64().ShouldBe(100_000L);
        await _orders.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Unavailable_item_returns_its_food_id_and_does_not_write()
    {
        var command = Arrange(available: false);

        var result = await HandleAsync(command);

        result.Error.Code.ShouldBe("ITEM_UNAVAILABLE");
        result.Error.Kind.ShouldBe(ErrorKind.Conflict);
        var details = JsonSerializer.SerializeToElement(result.Error.Details, WebJson);
        details.GetProperty("foodIds").EnumerateArray().Single().GetGuid().ShouldBe(command.Draft.Lines[0].FoodId);
        await _orders.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Invalid_promo_does_not_block_placement_and_writes_zero_discount()
    {
        var command = Arrange(invalidPromo: true);

        var order = (await HandleAsync(command)).Value;

        order.Discount.ShouldBe(0L);
        order.Total.ShouldBe(120_000L);
        await _orders.Received(1).AddAsync(Arg.Is<OrderPlacement>(value =>
            value.CustomerUserId == command.UserId && value.Discount == 0 && value.Total == 120_000L), Ct);
    }

    [Theory]
    [InlineData(600)]
    [InlineData(900)]
    public async Task Persisted_deadline_uses_the_fake_clock_and_the_accept_policy(int seconds)
    {
        var command = Arrange();
        _deadline.AcceptTimeoutSec.Returns(seconds);

        var order = (await HandleAsync(command)).Value;

        order.PlacedAt.ShouldBe(Now);
        order.AcceptDeadline.ShouldBe(Now.AddSeconds(seconds));
        await _orders.Received(1).AddAsync(Arg.Is<OrderPlacement>(value =>
            value.PlacedAt == Now && value.AcceptDeadline == Now.AddSeconds(seconds)), Ct);
    }

    private ValueTask<Result<PlacedOrder>> HandleAsync(PlaceOrderCommand command)
        => new PlaceOrderHandler(_checkout, _orders, _deadline, new FakeTimeProvider(Now), _customerContacts, _orderAccess).Handle(command, Ct);

    private PlaceOrderCommand Arrange(long? clientPrice = null, bool available = true, bool invalidPromo = false)
    {
        var foodId = Ids.New();
        var draft = new CheckoutDraft(Ids.New(), Ids.New(), [new CheckoutLine(foodId, 1, [], clientPrice)], "cash",
            PromoCode: invalidPromo ? "invalid-code" : null);
        var command = new PlaceOrderCommand(Ids.New(), draft);
        var point = GeoPoint.Create(35, 51).Value;
        var cityId = Ids.New();
        var restaurant = new RestaurantCheckoutSnapshot(draft.RestaurantId, cityId, point, true, true, true,
            20_000L, 0, 20, 30, 0);
        var address = new CustomerAddressSnapshot(draft.AddressId, "Home", "Main street 1", null, null,
            point, "Sara", "09121234567", cityId);
        var line = new PricedLine(foodId, "Pizza", 1, 100_000L, 100_000L, available, []);
        var cart = new PricedCart([line], available ? 100_000L : 0, 20_000L, 0, available ? 120_000L : 20_000L);
        var promo = invalidPromo ? new PromotionQuote("err", "PROMO_INVALID", 0) : new PromotionQuote("none", null, 0);
        var quote = new CheckoutQuote(cart, promo, 20, 30, ["cash"], 0, 0);
        var evaluated = new EvaluatedCheckout(quote, restaurant, new RestaurantOrderInfo("Kitchen", "02122334455", point, "Main street 2"), address);
        _checkout.EvaluateAsync(command.UserId, draft, Ct).Returns(Result<EvaluatedCheckout>.Success(evaluated));
        _deadline.AcceptTimeoutSec.Returns(600);
        _orders.NextNumberAsync(Ct).Returns("1001");
        _orderAccess.CanPlaceOrderAsync(command.UserId, Ct).Returns(true);
        _orders.AddAsync(Arg.Any<OrderPlacement>(), Ct).Returns(Ids.New());
        return command;
    }
}
