using System.Net;
using System.Net.Http.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Notifications;

public sealed class OrderNotificationTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_cash_order_notifies_the_restaurant_and_real_acceptance_notifies_the_customer_once()
    {
        var data = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var placed = await OrderingTestData.PlaceAsync(data.Customer, data.Draft(), Ct);
        placed.StatusCode.ShouldBe(HttpStatusCode.Created);
        var orderId = (await OrderingTestData.JsonAsync(placed, Ct)).GetProperty("order").GetProperty("id").GetGuid();
        var placedNotification = await WaitAsync(data.Restaurant.Id, NotificationKinds.RestaurantNewOrder);
        placedNotification.TargetId.ShouldBe(orderId);

        using var accepted = await data.Manager.PostAsJsonAsync($"/v1/r/orders/{orderId}/accept", new { prepMinutes = 20 }, Ct);
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        var acceptedEta = (await OrderingTestData.JsonAsync(accepted, Ct)).GetProperty("etaMin").GetInt32();
        var notification = await WaitAsync(data.CustomerId, NotificationKinds.OrderAccepted);
        notification.TargetScreen.ShouldBe("order");
        notification.TargetId.ShouldBe(orderId);
        notification.Audience.ShouldBe("customer");

        using var extended = await data.Manager.PostAsJsonAsync($"/v1/r/orders/{orderId}/extend", new { addMinutes = 5 }, Ct);
        extended.StatusCode.ShouldBe(HttpStatusCode.OK);
        var extendedEta = (await OrderingTestData.JsonAsync(extended, Ct)).GetProperty("etaMin").GetInt32();
        extendedEta.ShouldBe(acceptedEta + 5);
        await new RefundTestData(fx).WaitForOrderEventAsync<OrderStatusChanged>(orderId, Ct,
            value => value.Status == "PREPARING" && value.EtaMin == extendedEta);

        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        (await db.Notifications.CountAsync(x => x.RecipientId == data.CustomerId && x.TargetId == orderId
            && x.Kind == NotificationKinds.OrderAccepted, Ct)).ShouldBe(1);
    }

    [Theory]
    [InlineData("customer-canceled", NotificationKinds.RestaurantOrderCanceled, "restaurant")]
    [InlineData("restaurant-canceled", NotificationKinds.OrderCanceledByRestaurant, "customer")]
    [InlineData("rejected", NotificationKinds.OrderRejected, "customer")]
    [InlineData("ready", null, null)]
    [InlineData("pickup-ready", NotificationKinds.OrderReadyPickup, "customer")]
    [InlineData("on-the-way", NotificationKinds.OrderOnTheWay, "customer")]
    [InlineData("delivered", NotificationKinds.OrderDelivered, "customer")]
    [InlineData("expired-payment", null, null)]
    [InlineData("placed-expired", NotificationKinds.OrderExpired, "customer")]
    [InlineData("refunded", NotificationKinds.PaymentRefunded, "customer")]
    [InlineData("document", NotificationKinds.CourierDocumentExpiring, "courier")]
    public async Task Notifications_follow_the_event_kind_and_are_idempotent(string scenario, string? kind, string? audience)
    {
        var (data, orderId) = await PlaceForScenarioAsync(scenario);
        var source = Ids.New();
        var now = TimeProvider.System.GetUtcNow();
        var restaurantId = data.Restaurant.Id;
        var customerId = data.CustomerId;
        var courierId = Ids.New();
        OrderStatusChanged Status(string value) => new(source, now, orderId, restaurantId, customerId, value, 0, 0);
        IDomainEvent message = scenario switch
        {
            "customer-canceled" => new OrderCanceled(source, now, orderId, restaurantId, customerId, "customer", "mistake"),
            "restaurant-canceled" => new OrderCanceled(source, now, orderId, restaurantId, customerId, "restaurant", "busy"),
            "rejected" => Status("REJECTED"),
            "ready" or "pickup-ready" => Status("READY"),
            "on-the-way" => Status("ON_THE_WAY"),
            "delivered" => Status("DELIVERED"),
            "expired-payment" or "placed-expired" => new OrderExpired(source, now, orderId, restaurantId, customerId),
            "refunded" => new PaymentRefunded(source, now, Ids.New(), orderId, 20_000),
            "document" => new CourierDocumentExpiring(source, now, courierId, Ids.New(), DateOnly.FromDateTime(now.UtcDateTime), "soon"),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };
        if (message is PaymentRefunded refund)
        {
            // Exercise concurrent notification delivery without racing the order payment consumer.
            await Task.WhenAll(PublishRefundNotificationAsync(refund), PublishRefundNotificationAsync(refund));
        }

        if (message is CourierDocumentExpiring)
        {
            await Task.WhenAll(Publisher.PublishAsync(message, Ct), Publisher.PublishAsync(message, Ct));
        }
        else
        {
            // Replay through the whole publisher. Other modules also consume order and payment events.
            await Publisher.PublishAsync(message, Ct);
            await Publisher.PublishAsync(message, Ct);
        }

        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        var notifications = await db.Notifications.Where(x => x.SourceEventId == source).ToListAsync(Ct);
        if (kind is null)
        {
            notifications.ShouldBeEmpty();
            return;
        }
        var notification = notifications.Where(x => x.Kind == kind).ShouldHaveSingleItem();
        notification.Audience.ShouldBe(audience);
        notification.RecipientId.ShouldBe(audience switch { "restaurant" => restaurantId, "courier" => courierId, _ => customerId });
        notifications.Count.ShouldBe(scenario == "placed-expired" ? 2 : 1);
        if (scenario == "placed-expired")
            notifications.ShouldContain(x => x.Kind == NotificationKinds.RestaurantOrderExpired && x.RecipientId == restaurantId);
        if (scenario == "refunded")
            notification.Body.ShouldContain("\u06F2\u06F0\u066C\u06F0\u06F0\u06F0");
        if (scenario == "delivered")
            notification.TargetScreen.ShouldBe("rate");
    }

    private async Task<(CheckoutFixture Checkout, Guid OrderId)> PlaceForScenarioAsync(string scenario)
    {
        if (scenario == "expired-payment")
        {
            var payments = new PaymentTestData(fx);
            await payments.EnableAsync("zibal", 0, Ct);
            var online = await payments.PlaceZibalAsync(Ct);
            return (online.Checkout, online.Id);
        }

        var data = await new OrderingTestData(fx).CheckoutAsync(Ct);
        var pickup = scenario == "pickup-ready";
        var draft = new
        {
            restaurantId = data.Restaurant.Id,
            addressId = pickup ? Guid.Empty : data.AddressId,
            fulfillment = pickup ? "pickup" : "delivery",
            lines = new[] { new { foodId = data.FoodId, qty = 2, optionIds = Array.Empty<Guid>() } },
            payMethod = "cash",
        };
        using var placed = await OrderingTestData.PlaceAsync(data.Customer, draft, Ct);
        placed.StatusCode.ShouldBe(HttpStatusCode.Created);
        var orderId = (await OrderingTestData.JsonAsync(placed, Ct)).GetProperty("order").GetProperty("id").GetGuid();
        return (data, orderId);
    }

    private async Task PublishRefundNotificationAsync(PaymentRefunded refund)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var consumer = scope.ServiceProvider.GetServices<IIntegrationEventConsumer<PaymentRefunded>>()
            .OfType<PaymentNotificationConsumers>().Single();
        await consumer.HandleAsync(refund, Ct);
    }

    private IOutboxPublisher Publisher => fx.Api.Services.GetRequiredService<IOutboxPublisher>();

    private async Task<Notification> WaitAsync(Guid recipient, string kind)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        while (true)
        {
            var notification = await db.Notifications.AsNoTracking().SingleOrDefaultAsync(
                x => x.RecipientId == recipient && x.Kind == kind, timeout.Token);
            if (notification is not null)
                return notification;
            await Task.Delay(50, timeout.Token);
        }
    }
}
