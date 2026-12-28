using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Finance.Tests;

public sealed class CommissionReportTests
{
    [Fact]
    public async Task City_admin_cannot_request_another_city()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(Ids.New()));
        var orders = Substitute.For<ICommissionOrderReads>();
        var handler = new GetCommissionReportHandler(scopes, orders);

        var result = await handler.Handle(new GetCommissionReportQuery(actor, Ids.New(), null,
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 2)), ct);

        result.Error.ShouldBe(CommonErrors.Forbidden);
        orders.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task City_scope_is_used_when_the_filter_is_omitted()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var city = Ids.New();
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(city));
        var orders = Substitute.For<ICommissionOrderReads>();
        var start = new DateTimeOffset(2026, 11, 30, 20, 30, 0, TimeSpan.Zero);
        orders.SummarizeAsync(city, null, start, start.AddDays(1), ct).Returns((IReadOnlyList<OrderCommission>)
            [new OrderCommission("delivery", "loghmechi", 1, 550_000, 66_000, 50_000)]);
        var handler = new GetCommissionReportHandler(scopes, orders);

        var result = await handler.Handle(new GetCommissionReportQuery(actor, null, null,
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 1)), ct);

        result.Value.Rows.Single().DeliveryProvider.ShouldBe("LOGHMECHI");
        result.Value.Total.Commission.ShouldBe(66_000);
    }
}
