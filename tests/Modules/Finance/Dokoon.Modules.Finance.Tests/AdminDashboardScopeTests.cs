using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Finance.Tests;

public sealed class AdminDashboardScopeTests
{
    [Fact]
    public async Task City_without_an_authoritative_roster_cannot_fall_back_to_global_totals()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var city = Ids.New();
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(city));
        var roster = Substitute.For<IDashboardCourierRoster>();
        roster.ApprovedUserIdsAsync(city, ct).Returns((IReadOnlyList<Guid>?)null);
        var restaurants = Substitute.For<IRestaurantFinanceScope>();
        var orders = Substitute.For<IDashboardOrderReads>();
        var handler = new GetAdminDashboardHandler(scopes, restaurants, roster, Substitute.For<IDashboardCourierPresence>(),
            orders, TimeProvider.System);

        var result = await handler.Handle(new GetAdminDashboardQuery(actor, null), ct);

        result.Error.ShouldBe(CommonErrors.Forbidden);
        orders.ReceivedCalls().ShouldBeEmpty();
        restaurants.ReceivedCalls().ShouldBeEmpty();
    }
}
