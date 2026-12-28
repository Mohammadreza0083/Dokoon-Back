using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Finance.Tests;

public sealed class AdminDashboardScopeTests
{
    [Fact]
    public async Task Missing_city_roster_is_labelled_incomplete_and_other_metrics_remain_available()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var city = Ids.New();
        var now = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(city));
        var roster = Substitute.For<IDashboardCourierRoster>();
        roster.ApprovedUserIdsAsync(city, ct).Returns((IReadOnlyList<Guid>?)null);
        var restaurants = Substitute.For<IRestaurantFinanceScope>();
        restaurants.CountsAsync(city, now, ct).Returns(new RestaurantDashboardCounts(2, 3));
        var orders = Substitute.For<IDashboardOrderReads>();
        orders.StreamAsync(city, Arg.Any<DateTimeOffset>(), now).Returns(EmptyOrders());
        var presence = Substitute.For<IDashboardCourierPresence>();
        var handler = new GetAdminDashboardHandler(scopes, restaurants, roster, presence, orders, new FakeTimeProvider(now));

        var result = await handler.Handle(new GetAdminDashboardQuery(actor, Ids.New()), ct);

        result.Value.Tiles.CourierCountsIncomplete.ShouldBeTrue();
        result.Value.Tiles.CouriersTotal.ShouldBe(0);
        result.Value.Tiles.RestaurantsOnline.ShouldBe(2);
        presence.ReceivedCalls().ShouldBeEmpty();
    }

    private static async IAsyncEnumerable<DashboardOrder> EmptyOrders()
    {
        await Task.CompletedTask;
        yield break;
    }
}
