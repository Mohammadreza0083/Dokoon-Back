using System.Net;
using Dokoon.Modules.Ordering.Application.Admin;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class AdminOrderAccessTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Admin_search_uses_order_city_and_exact_normalized_phone_and_returns_only_a_mask()
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var city = Ids.New();
        var matches = CreateOrder("90901001", city, "09125432110", now);
        var outside = CreateOrder("90901002", Ids.New(), matches.RecipientPhone, now);
        db.Orders.AddRange(matches, outside);
        await db.SaveChangesAsync(Ct);

        var store = scope.ServiceProvider.GetRequiredService<IAdminOrderStore>();
        var page = await store.ListAsync(city, new AdminOrderFilter(null, " \u06F0\u06F9\u06F1\u06F2 5432110 ",
            "NEW", "DELIVERY", null, null, null, null, 1, 20), Ct);

        page.Total.ShouldBe(1);
        var item = page.Items.ShouldHaveSingleItem();
        item.Id.ShouldBe(matches.Id);
        item.CustomerPhone.ShouldBe("0912***2110");
        (await store.GetAsync(outside.Id, city, tracked: true, Ct)).ShouldBeNull();

        var live = await store.LiveAsync(city, 20, Ct);
        live.ShouldHaveSingleItem().Id.ShouldBe(matches.Id);
    }

    [Fact]
    public async Task Order_report_resolution_is_city_scoped_and_cannot_be_overwritten()
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var city = Ids.New();
        var localOrder = CreateOrder("90901003", city, "09125432110", now);
        var otherOrder = CreateOrder("90901004", Ids.New(), "09125432110", now);
        var localReport = new OrderReportEntry
        {
            Id = Ids.New(), OrderId = localOrder.Id, UserId = localOrder.CustomerUserId,
            TypeId = "delivery", Text = "Delivery issue", At = now,
        };
        var otherReport = new OrderReportEntry
        {
            Id = Ids.New(), OrderId = otherOrder.Id, UserId = otherOrder.CustomerUserId,
            TypeId = "delivery", Text = "Outside city", At = now,
        };
        db.Orders.AddRange(localOrder, otherOrder);
        db.OrderReports.AddRange(localReport, otherReport);
        await db.SaveChangesAsync(Ct);

        var store = scope.ServiceProvider.GetRequiredService<IAdminOrderReportStore>();
        var assignedReports = await store.ListAsync(city, null, 20, Ct);
        assignedReports.ShouldHaveSingleItem().Id.ShouldBe(localReport.Id);
        var forbidden = await store.ResolveAsync(otherReport.Id, city, "Contacted the customer", now, Ct);
        forbidden.Error.Code.ShouldBe(CommonErrors.NotFound.Code);

        (await store.ResolveAsync(localReport.Id, city, "Contacted the customer", now, Ct)).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
        var duplicate = await store.ResolveAsync(localReport.Id, city, "Another resolution", now, Ct);
        duplicate.Error.Code.ShouldBe("ORDER_REPORT_RESOLVED");
        var resolved = await store.ListAsync(city, null, 20, Ct);
        resolved.ShouldHaveSingleItem().Resolved.ShouldBeTrue();
    }

    [Theory]
    [InlineData("/v1/admin/orders/live")]
    [InlineData("/v1/admin/order-reports")]
    public async Task Admin_orders_require_an_admin_session(string route)
    {
        using var anonymous = fx.Api.CreateClient();
        using var response = await anonymous.GetAsync(route, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static Order CreateOrder(string number, Guid city, string phone, DateTimeOffset now)
    {
        var location = GeoPoint.Create(35, 51).Value;
        return Order.Place(new OrderPlacement(number, Ids.New(), Ids.New(), "Test Kitchen", location, 12m,
            new OrderAddress(Ids.New(), "Home", "Example Street 1", null, null, location, city), "Recipient",
            phone, "self", [new OrderLine(Ids.New(), "Pizza", 1, 100_000, 100_000, [])], 100_000L,
            20_000L, 0L, 120_000L, 20, 30, null, now, now.AddMinutes(5)));
    }
}
