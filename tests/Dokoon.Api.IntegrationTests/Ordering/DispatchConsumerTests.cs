using System.Net;
using System.Text.Json;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class DispatchConsumerTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly OrderingTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string CourierName = "Sam";
    private const string CourierPhone = "09120000000";

    [Fact]
    public async Task Courier_assigned_is_visible_to_customer_and_restaurant()
    {
        var data = await _data.CheckoutAsync(Ct);
        var now = TimeProvider.System.GetUtcNow();
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Preparing, now, Ct);

        await PublishAsync(fx, Assigned(order.Id, now.AddSeconds(3)), Ct);

        var customer = (await DetailAsync(data.Customer, $"/v1/orders/{order.Id}")).GetProperty("courier");
        customer.GetProperty("name").GetString().ShouldBe(CourierName);
        customer.GetProperty("phone").GetString().ShouldBe(CourierPhone);
        var restaurant = (await DetailAsync(data.Manager, $"/v1/r/orders/{order.Id}")).GetProperty("courier");
        restaurant.GetProperty("canCall").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Delivery_picked_up_moves_a_ready_order_to_on_the_way()
    {
        var data = await _data.CheckoutAsync(Ct);
        var now = TimeProvider.System.GetUtcNow();
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Ready, now, Ct);
        var courier = await SeedAssignedCourierAsync(order.Id);

        await PublishAsync(fx, new DeliveryPickedUp(Ids.New(), now.AddSeconds(4), order.Id, courier), Ct);

        var detail = await DetailAsync(data.Customer, $"/v1/orders/{order.Id}");
        detail.GetProperty("status").GetString().ShouldBe("ON_THE_WAY");
    }

    [Fact]
    public async Task Delivery_completed_closes_the_order_and_collects_cash()
    {
        var data = await _data.CheckoutAsync(Ct);
        var now = TimeProvider.System.GetUtcNow();
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.OnTheWay, now, Ct);

        var courier = await SeedAssignedCourierAsync(order.Id);

        await PublishAsync(fx, new DeliveryCompleted(Ids.New(), now.AddSeconds(4), order.Id, courier,
            null, true, order.Total, 52_000, order.Total != 52_000, order.DeliveryFee), Ct);

        var detail = await DetailAsync(data.Customer, $"/v1/orders/{order.Id}");
        detail.GetProperty("status").GetString().ShouldBe("DELIVERED");
        detail.GetProperty("paymentStatus").GetString().ShouldBe("cash_collected");
    }

    [Fact]
    public async Task A_canceled_order_is_unchanged_and_does_not_dead_letter_the_event()
    {
        var data = await _data.CheckoutAsync(Ct);
        var now = TimeProvider.System.GetUtcNow();
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.CanceledByCustomer, now, Ct);

        var message = await PublishAsync(fx, Assigned(order.Id, now.AddSeconds(3)), Ct);

        message.Attempts.ShouldBe(0);
        message.Error.ShouldBeNull();
        var detail = await DetailAsync(data.Customer, $"/v1/orders/{order.Id}");
        detail.GetProperty("status").GetString().ShouldBe("CANCELED_BY_CUSTOMER");
        detail.GetProperty("courier").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    internal static CourierAssigned Assigned(Guid orderId, DateTimeOffset now)
        => new(Ids.New(), now, orderId, Ids.New(), null, CourierName, CourierPhone);

    internal static async Task<OutboxMessage> PublishAsync(ApiStackFixture fixture, IDomainEvent integrationEvent, CancellationToken ct)
    {
        await using var db = DispatchDbContext.Create(fixture.AppConnection);
        var type = integrationEvent.GetType();
        var messages = db.Set<OutboxMessage>();
        messages.Add(new OutboxMessage
        {
            Id = integrationEvent.EventId,
            OccurredAt = integrationEvent.OccurredAt,
            Type = OutboxMessage.TypeNameOf(type),
            Payload = JsonSerializer.Serialize(integrationEvent, type),
        });
        await db.SaveChangesAsync(ct);

        var clock = TimeProvider.System;
        var start = clock.GetTimestamp();
        OutboxMessage message;
        do
        {
            message = await messages.AsNoTracking().SingleAsync(row => row.Id == integrationEvent.EventId, ct);
            if (message.ProcessedAt.HasValue)
                return message;
            if (message.Attempts >= OutboxProcessor.MaxAttempts || message.Error is not null)
                break;
            await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
        }
        while (clock.GetElapsedTime(start) < TimeSpan.FromSeconds(5));

        message.ProcessedAt.ShouldNotBeNull($"{type.Name} was not dispatched. Outbox error: {message.Error}");
        return message;
    }

    private async Task<Guid> SeedAssignedCourierAsync(Guid orderId)
    {
        var courier = Ids.New();
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        var updated = await db.Orders.Where(order => order.Id == orderId).ExecuteUpdateAsync(setters => setters
            .SetProperty(order => order.CourierUserId, courier)
            .SetProperty(order => order.CourierName, CourierName)
            .SetProperty(order => order.CourierPhone, CourierPhone), Ct);
        updated.ShouldBe(1);
        return courier;
    }

    private static async Task<JsonElement> DetailAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await OrderingTestData.JsonAsync(response, Ct);
    }
}
