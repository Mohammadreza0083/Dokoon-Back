using Dokoon.Modules.Customers.Application.Admin;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Customers.Tests.Application;

public sealed class AdminCustomerProjectionTests
{
    [Fact]
    public async Task Profile_uses_the_admin_city_for_totals_and_recent_orders_and_localizes_the_order_status()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UnixEpoch;
        var customer = CustomerProfile.Create(Ids.New(), "CUSTOMER", now);
        var city = Ids.New();
        customer.MoveTo(city);
        var directory = Substitute.For<IAdminCustomerDirectory>();
        directory.GetMaskedMobilesAsync(Arg.Any<IReadOnlyList<Guid>>(), ct)
            .Returns(new Dictionary<Guid, string> { [customer.Id] = "0912***5678" });
        var orders = Substitute.For<IAdminCustomerOrders>();
        orders.TotalsAsync(Arg.Any<IReadOnlyList<Guid>>(), city, ct)
            .Returns(new Dictionary<Guid, AdminCustomerOrderTotals> { [customer.Id] = new(1, 400_000) });
        var orderId = Ids.New();
        orders.ListAsync(customer.Id, city, null, 10, ct)
            .Returns(new[] { new AdminCustomerOrder(orderId, "1001", "Restaurant", "DELIVERED", 400_000, now) });
        var cities = Substitute.For<IPublicCityNames>();
        cities.GetNameAsync(city, ct).Returns("City");

        var actual = await new AdminCustomerProjection(directory, orders, cities).ProfileAsync(customer, city, now, ct);

        actual.Phone.ShouldBe("0912***5678");
        actual.Orders.ShouldBe(1);
        actual.TotalSpent.ShouldBe(400_000L);
        var order = actual.RecentOrders.ShouldHaveSingleItem();
        order.Id.ShouldBe(orderId);
        order.StatusLabel.ShouldBe("\u062A\u062D\u0648\u06CC\u0644 \u0634\u062F");
    }
}
