using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>
/// Turns committed order events into realtime frames: the restaurant channel gets the panel view,
/// the order channel gets the customer's status view. It runs from the outbox after commit, so a
/// rolled-back order is never announced.
/// </summary>
public sealed class OrderRealtimePublisher(OrderingDbContext db, IRealtimeBus bus) :
    IIntegrationEventConsumer<OrderPlaced>,
    IIntegrationEventConsumer<OrderStatusChanged>,
    IIntegrationEventConsumer<OrderCanceled>,
    IIntegrationEventConsumer<OrderExpired>
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public Task HandleAsync(OrderPlaced integrationEvent, CancellationToken ct)
        => PublishAsync(integrationEvent.OrderId, "order.created", order => order.ToDto(), ct);

    public Task HandleAsync(OrderStatusChanged integrationEvent, CancellationToken ct)
        => PublishAsync(integrationEvent.OrderId, "order.updated", order => order.ToDto(), ct);

    public Task HandleAsync(OrderCanceled integrationEvent, CancellationToken ct)
        => PublishAsync(integrationEvent.OrderId, "order.cancelled",
            order => new { orderId = order.Id, reason = order.RejectReasonLabel ?? order.CancelReasonId }, ct);

    public Task HandleAsync(OrderExpired integrationEvent, CancellationToken ct)
        => PublishAsync(integrationEvent.OrderId, "order.expired", order => new { orderId = order.Id }, ct);

    private async Task PublishAsync(Guid orderId, string restaurantEvent, Func<Order, object> restaurantData,
        CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(value => value.Id == orderId, ct);
        if (order is null)
        {
            return;
        }

        await bus.PublishAsync(RealtimeChannels.Restaurant(order.RestaurantId),
            new RealtimeEvent(restaurantEvent, JsonSerializer.SerializeToElement(restaurantData(order), Web)), ct);
        await bus.PublishAsync(RealtimeChannels.Order(order.Id), new RealtimeEvent("status",
            JsonSerializer.SerializeToElement(new
            {
                status = order.Status.ToContract(),
                step = order.Step,
                etaMin = order.EtaMin,
                etaMax = order.EtaMax,
            }, Web)), ct);
    }
}
