using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Ordering;

public static class PersistedOrderTestData
{
    public static async Task<Order> SeedAsync(ApiStackFixture fx, CheckoutFixture fixture, OrderStatus status, DateTimeOffset placedAt,
        CancellationToken ct, DateTimeOffset? deadline = null, IReadOnlyList<OrderOption>? options = null, int prepMinutes = 15,
        string addressText = OrderingTestData.AddressText, bool publishEvents = true)
    {
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        var number = await db.Database.SqlQuery<long>($"SELECT nextval('ordering.order_number_seq') AS \"Value\"").SingleAsync(ct);
        var point = fixture.City.At(0.05, 0.05);
        var acceptDeadline = deadline ?? placedAt.AddMinutes(10);
        var snapshotOptions = options ?? [];
        var unitPrice = OrderingTestData.FoodPrice + snapshotOptions.Sum(option => option.PriceDelta);
        var itemsTotal = unitPrice * 2;
        var order = Order.Place(new OrderPlacement(number.ToString(System.Globalization.CultureInfo.InvariantCulture),
            fixture.CustomerId, fixture.Restaurant.Id, fixture.Restaurant.Name, fixture.Restaurant.Location, 0,
            new OrderAddress(fixture.AddressId, "Home", addressText, null, null, point, fixture.City.CityId),
            "Sara", OrderingTestData.RecipientPhone, "self",
            [new(fixture.FoodId, "Pizza", 2, unitPrice, itemsTotal, snapshotOptions)], itemsTotal, 20_000L, 0, itemsTotal + 20_000L,
            20, 30, null, placedAt, acceptDeadline));

        var now = placedAt.AddSeconds(1);
        if (status is OrderStatus.Preparing or OrderStatus.Ready or OrderStatus.OnTheWay or OrderStatus.Delivered)
            order.Accept(prepMinutes, 5, now).IsSuccess.ShouldBeTrue();
        if (status is OrderStatus.Ready or OrderStatus.OnTheWay or OrderStatus.Delivered)
            order.MarkReady(now.AddSeconds(1)).IsSuccess.ShouldBeTrue();
        if (status is OrderStatus.OnTheWay or OrderStatus.Delivered)
        {
            // Historical fixtures exercise handover to populate the transit timestamps and events.
            var courier = typeof(Order).GetProperty(nameof(Order.CourierUserId))!;
            courier.SetValue(order, Dokoon.SharedKernel.Ids.New());
            order.HandOver(now.AddSeconds(2)).IsSuccess.ShouldBeTrue();
            courier.SetValue(order, null);
        }
        if (status == OrderStatus.Delivered)
            order.Deliver(true, now.AddSeconds(3)).IsSuccess.ShouldBeTrue();
        if (status == OrderStatus.Rejected)
            order.Reject("busy", "Busy", now).IsSuccess.ShouldBeTrue();
        if (status == OrderStatus.Expired)
            order.Expire(acceptDeadline).IsSuccess.ShouldBeTrue();
        if (status == OrderStatus.CanceledByCustomer)
            order.CancelByCustomer("mistake", null, now).IsSuccess.ShouldBeTrue();
        order.Status.ShouldBe(status);
        if (!publishEvents)
            order.ClearDomainEvents();
        db.Set<Order>().Add(order);
        await db.SaveChangesAsync(ct);
        return order;
    }
}
