using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Finance.Tests;

public sealed class DebtPaymentsTests
{
    [Theory]
    [InlineData(110, 100, 10)]
    [InlineData(175, 125, 50)]
    public void Largest_city_is_paid_first_and_any_excess_stays_in_that_city(long amount, long firstAmount, long secondAmount)
    {
        var first = Ids.New();
        var second = Ids.New();
        var allocations = DebtPaymentAllocation.Allocate(amount, [new CityDebt(second, 50), new CityDebt(first, 100)], Ids.New());
        allocations[first].ShouldBe(firstAmount);
        allocations[second].ShouldBe(secondAmount);
        allocations.Values.Sum().ShouldBe(amount);
    }

    [Fact]
    public async Task Unapplied_debt_payments_reduce_only_their_city_and_cash_debt_balance()
    {
        var ct = TestContext.Current.CancellationToken;
        var restaurant = Ids.New();
        var city = Ids.New();
        var other = Ids.New();
        var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var store = Substitute.For<IFrozenStatementStore>();
        store.ReadDebtSnapshotAsync(restaurant, null, ct).Returns(new DebtSnapshot(new HashSet<Guid>(),
            [new DebtAccount(restaurant, city, "Cafe", 100, now, null), new DebtAccount(restaurant, other, "Cafe", 10, now, null)],
            [new DebtPaymentBalance(restaurant, city, 120, now)]));
        var orders = Substitute.For<IRestaurantFinanceOrders>();
        orders.AggregateDebtAccrualsAsync(restaurant, null, now, Arg.Any<IReadOnlySet<Guid>>(), ct)
            .Returns(Array.Empty<FinanceDebtAccrual>());
        var reader = new RestaurantDebtReader(store, orders, new FakeTimeProvider(now));

        var remaining = (await reader.ReadAsync(restaurant, null, ct)).ShouldHaveSingleItem();
        remaining.CityId.ShouldBe(other);
        remaining.Outstanding.ShouldBe(10);
    }

    [Theory]
    [InlineData(0, 1, "NO_DEBT")]
    [InlineData(10, 11, "AMOUNT_INVALID")]
    public async Task Start_rejects_amounts_outside_current_debt(long debt, long amount, string code)
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = Ids.New();
        var restaurant = Ids.New();
        var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var catalog = Substitute.For<IRestaurantCatalog>();
        catalog.RestaurantOfManagerAsync(manager, ct).Returns(restaurant);
        var store = Substitute.For<IFrozenStatementStore>();
        store.ReadDebtSnapshotAsync(restaurant, null, ct).Returns(new DebtSnapshot(new HashSet<Guid>(),
            [new DebtAccount(restaurant, Ids.New(), "Cafe", debt, now, null)]));
        var orders = Substitute.For<IRestaurantFinanceOrders>();
        orders.AggregateDebtAccrualsAsync(restaurant, null, now, Arg.Any<IReadOnlySet<Guid>>(), ct)
            .Returns(Array.Empty<FinanceDebtAccrual>());
        var payments = Substitute.For<IDebtPaymentInitiator>();
        var handler = new StartRestaurantDebtPaymentHandler(catalog,
            new RestaurantDebtReader(store, orders, new FakeTimeProvider(now)), payments);

        var result = await handler.Handle(new StartRestaurantDebtPaymentCommand(manager, amount, false), ct);
        result.Error.Code.ShouldBe(code);
        await payments.DidNotReceive().StartAsync(Arg.Any<DebtPaymentStartRequest>(), ct);
    }

    [Theory]
    [InlineData(true, "restaurant-web")]
    [InlineData(false, "restaurant-android")]
    public async Task Start_uses_manager_restaurant_and_correct_return_app(bool cookie, string app)
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = Ids.New();
        var restaurant = Ids.New();
        var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var catalog = Substitute.For<IRestaurantCatalog>();
        catalog.RestaurantOfManagerAsync(manager, ct).Returns(restaurant);
        var store = Substitute.For<IFrozenStatementStore>();
        store.ReadDebtSnapshotAsync(restaurant, null, ct).Returns(new DebtSnapshot(new HashSet<Guid>(),
            [new DebtAccount(restaurant, Ids.New(), "Cafe", 10, now, null)]));
        var orders = Substitute.For<IRestaurantFinanceOrders>();
        orders.AggregateDebtAccrualsAsync(restaurant, null, now, Arg.Any<IReadOnlySet<Guid>>(), ct)
            .Returns(Array.Empty<FinanceDebtAccrual>());
        var payments = Substitute.For<IDebtPaymentInitiator>();
        payments.StartAsync(new DebtPaymentStartRequest(restaurant, manager, 5, app), ct)
            .Returns(Result<PaymentStarted>.Success(new PaymentStarted(Ids.New(), "test", "https://example.test/pay", now.AddMinutes(15))));
        var handler = new StartRestaurantDebtPaymentHandler(catalog,
            new RestaurantDebtReader(store, orders, new FakeTimeProvider(now)), payments);

        var result = await handler.Handle(new StartRestaurantDebtPaymentCommand(manager, 5, cookie), ct);
        result.Value.Provider.ShouldBe("test");
        result.Value.ExpiresAt.ShouldBe(now.AddMinutes(15));
    }
}
