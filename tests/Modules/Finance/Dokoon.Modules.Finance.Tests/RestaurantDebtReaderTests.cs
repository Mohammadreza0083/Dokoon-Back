using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Finance.Tests;

public sealed class RestaurantDebtReaderTests
{
    [Fact]
    public async Task Latest_closed_carry_and_live_accrual_are_combined_without_offsetting_another_city()
    {
        var ct = TestContext.Current.CancellationToken;
        var restaurant = Ids.New();
        var city = Ids.New();
        var otherCity = Ids.New();
        var finalized = new HashSet<Guid> { Ids.New() };
        var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var previousOffset = now.AddDays(-1);
        var snapshots = Substitute.For<IFrozenStatementStore>();
        snapshots.ReadDebtSnapshotAsync(restaurant, null, ct).Returns(new DebtSnapshot(finalized,
        [
            new DebtAccount(restaurant, city, "Kitchen", 15, previousOffset, previousOffset),
        ]));
        var orders = Substitute.For<IRestaurantFinanceOrders>();
        orders.AggregateDebtAccrualsAsync(restaurant, null, now, finalized, ct).Returns(
            (IReadOnlyList<FinanceDebtAccrual>)
            [
                new(restaurant, city, "Renamed Kitchen", now, 105, 0, 105, 10, true, 105, false, 2),
                new(restaurant, otherCity, "Renamed Kitchen", now, 500, 0, 500, 0, false, 0, false, 1),
                new(restaurant, city, "Renamed Kitchen", now, 5, 0, 5, 0, false, 0, false, 1),
            ]);
        var reader = new RestaurantDebtReader(snapshots, orders, new FakeTimeProvider(now));

        var account = (await reader.ReadAsync(restaurant, null, ct)).ShouldHaveSingleItem();

        account.CityId.ShouldBe(city);
        // Two orders accrue 10 each, then online revenue offsets five in the same city.
        account.Outstanding.ShouldBe(30);
        account.Name.ShouldBe("Renamed Kitchen");
        account.LastOffsetAt.ShouldBe(previousOffset);
        await orders.Received(1).AggregateDebtAccrualsAsync(restaurant, null, now, finalized, ct);
    }

    [Theory]
    [InlineData(79, "ok", false)]
    [InlineData(80, "warn", false)]
    [InlineData(100, "capped", true)]
    public async Task Restaurant_reads_its_own_debt_with_the_checkout_cap(long owed, string level, bool disabled)
    {
        var ct = TestContext.Current.CancellationToken;
        var manager = Ids.New();
        var restaurant = Ids.New();
        var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var catalog = Substitute.For<IRestaurantCatalog>();
        catalog.RestaurantOfManagerAsync(manager, ct).Returns(restaurant);
        var snapshots = Substitute.For<IFrozenStatementStore>();
        snapshots.ReadDebtSnapshotAsync(restaurant, null, ct).Returns(new DebtSnapshot(new HashSet<Guid>(),
            [new DebtAccount(restaurant, Ids.New(), "Kitchen", owed, now, null)]));
        snapshots.ListForRestaurantAsync(restaurant, 25, ct).Returns([]);
        var orders = Substitute.For<IRestaurantFinanceOrders>();
        orders.AggregateDebtAccrualsAsync(restaurant, null, now, Arg.Any<IReadOnlySet<Guid>>(), ct).Returns(Array.Empty<FinanceDebtAccrual>());
        var policy = Substitute.For<IGlobalFinancePolicy>();
        policy.ReadAsync(ct).Returns(new GlobalFinancePolicy(12, 5_000, 80, null, []));
        var restaurants = Substitute.For<IRestaurantFinanceScope>();
        restaurants.DebtCapOverridesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), ct).Returns(new Dictionary<Guid, long> { [restaurant] = 100 });
        var handler = new GetRestaurantDebtHandler(catalog, restaurants,
            new RestaurantDebtReader(snapshots, orders, new FakeTimeProvider(now)), snapshots, policy);

        var debt = (await handler.Handle(new GetRestaurantDebtQuery(manager), ct)).Value;

        debt.Outstanding.ShouldBe(owed);
        debt.Cap.ShouldBe(100);
        debt.WarnAt.ShouldBe(80);
        debt.Level.ShouldBe(level);
        debt.CashDisabled.ShouldBe(disabled);
        debt.CashDisabledReason.ShouldBe(disabled ? "DEBT_CAP" : null);
        (await handler.Handle(new GetRestaurantDebtQuery(Ids.New()), ct)).Error.ShouldBe(CommonErrors.Forbidden);
    }

    [Fact]
    public async Task Global_filtered_rows_include_restaurant_totals_but_city_admins_only_read_their_city()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var restaurant = Ids.New();
        var city = Ids.New();
        var otherCity = Ids.New();
        var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
        var finalized = new HashSet<Guid>();
        var local = new DebtAccount(restaurant, city, "Kitchen", 80, now, null);
        var remote = new DebtAccount(restaurant, otherCity, "Kitchen", 20, now, null);
        var snapshots = Substitute.For<IFrozenStatementStore>();
        snapshots.ReadDebtSnapshotAsync(null, null, ct).Returns(new DebtSnapshot(finalized, [local, remote]));
        snapshots.ReadDebtSnapshotAsync(null, city, ct).Returns(new DebtSnapshot(finalized, [local]));
        var orders = Substitute.For<IRestaurantFinanceOrders>();
        orders.AggregateDebtAccrualsAsync(null, null, now, finalized, ct).Returns(Array.Empty<FinanceDebtAccrual>());
        orders.AggregateDebtAccrualsAsync(null, city, now, finalized, ct).Returns(Array.Empty<FinanceDebtAccrual>());
        var reader = new RestaurantDebtReader(snapshots, orders, new FakeTimeProvider(now));
        var scopes = Substitute.For<IAdminCityScope>();
        var policy = Substitute.For<IGlobalFinancePolicy>();
        policy.ReadAsync(ct).Returns(new GlobalFinancePolicy(12, 100, 80, null, []));
        var restaurants = Substitute.For<IRestaurantFinanceScope>();
        restaurants.DebtCapOverridesAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { restaurant })), ct)
            .Returns(new Dictionary<Guid, long>());
        var handler = new ListRestaurantDebtsHandler(scopes, reader, policy, restaurants);
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(null));
        var query = new ListRestaurantDebtsQuery(actor, city, "warn", "Kitchen", 1, 1);

        var global = (await handler.Handle(query, ct)).Value;
        global.Total.ShouldBe(1);
        var globalRow = global.Items.ShouldHaveSingleItem();
        globalRow.Outstanding.ShouldBe(80);
        globalRow.CashDisabled.ShouldBeFalse();
        globalRow.CheckoutCashDisabled.ShouldBe(true);
        globalRow.RestaurantOutstanding.ShouldBe(100);
        await snapshots.Received(1).ReadDebtSnapshotAsync(null, null, ct);

        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(city));
        var scoped = (await handler.Handle(query with { CityId = null }, ct)).Value;
        scoped.Total.ShouldBe(1);
        var localRow = scoped.Items.ShouldHaveSingleItem();
        localRow.Outstanding.ShouldBe(80);
        localRow.CashDisabled.ShouldBeFalse();
        localRow.RestaurantOutstanding.ShouldBeNull();
        localRow.CheckoutCashDisabled.ShouldBeNull();
        await snapshots.Received(1).ReadDebtSnapshotAsync(null, city, ct);
        var forbidden = await handler.Handle(query with { CityId = otherCity }, ct);
        forbidden.Error.Code.ShouldBe(CommonErrors.Forbidden.Code);
        await snapshots.DidNotReceive().ReadDebtSnapshotAsync(null, otherCity, ct);
    }
}
