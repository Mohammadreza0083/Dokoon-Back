using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.Modules.Ordering.Domain.Orders;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Ordering.Tests.Application;

public sealed class AcceptOrderHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly IRestaurantCatalog _catalog = Substitute.For<IRestaurantCatalog>();
    private readonly IRestaurantOrderStore _orders = Substitute.For<IRestaurantOrderStore>();
    private readonly IRouteEstimator _routes = Substitute.For<IRouteEstimator>();

    [Fact]
    public async Task Acceptance_derives_both_etas_from_prep_and_the_estimated_route()
    {
        var command = new AcceptOrderCommand(Ids.New(), Ids.New(), 27);
        var restaurantId = Ids.New();
        var start = GeoPoint.Create(35.7, 51.4).Value;
        var end = GeoPoint.Create(35.73, 51.41).Value;
        _catalog.RestaurantOfManagerAsync(command.ManagerId, Ct).Returns(restaurantId);
        _orders.GetOwnedAsync(command.OrderId, restaurantId, Ct)
            .Returns(new RestaurantOrderForAcceptance(command.OrderId, OrderStatus.Placed, start, end, Now.AddMinutes(1)));
        _routes.EstimateMinutesAsync(start, end, Ct).Returns(13);
        _orders.AcceptAsync(command.OrderId, restaurantId, 27, 13, Now, Ct).Returns(Result.Success());

        var accepted = (await new AcceptOrderHandler(_catalog, _orders, _routes, new FakeTimeProvider(Now))
            .Handle(command, Ct)).Value;

        accepted.Id.ShouldBe(command.OrderId);
        accepted.Status.ShouldBe(OrderStatus.Preparing);
        accepted.EtaMin.ShouldBe(40);
        accepted.EtaMax.ShouldBe(50);
        await _routes.Received(1).EstimateMinutesAsync(start, end, Ct);
        await _orders.Received(1).AcceptAsync(command.OrderId, restaurantId, 27, 13, Now, Ct);
    }
}
