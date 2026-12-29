using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using DomainOrder = Dokoon.Modules.Ordering.Domain.Orders.Order;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>
/// Turns committed order events into realtime frames: the restaurant channel gets the panel view,
/// the order channel gets the customer's status view. It runs from the outbox after commit, so a
/// rolled-back order is never announced. Delivery is best-effort: a Redis outage must not
/// dead-letter an order event that is already committed.
/// </summary>
public sealed partial class OrderRealtimePublisher(OrderingDbContext db, IRealtimeBus bus, ILogger<OrderRealtimePublisher> logger) :
    IIntegrationEventConsumer<OrderPlaced>,
    IIntegrationEventConsumer<OrderCourierRequested>,
    IIntegrationEventConsumer<OrderStatusChanged>,
    IIntegrationEventConsumer<OrderCanceled>,
    IIntegrationEventConsumer<OrderExpired>
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public Task HandleAsync(OrderPlaced integrationEvent, CancellationToken ct)
        => PublishAsync(integrationEvent.OrderId, "order.created", order => order.ToDto(), ct);

    public Task HandleAsync(OrderCourierRequested integrationEvent, CancellationToken ct)
        => PublishAsync(integrationEvent.OrderId, "order.updated", order => order.ToDto(), ct, "order.updated");

    public Task HandleAsync(OrderStatusChanged integrationEvent, CancellationToken ct)
        => PublishAsync(integrationEvent.OrderId, "order.updated", order => order.ToDto(), ct);

    public Task HandleAsync(OrderCanceled integrationEvent, CancellationToken ct)
        => PublishAsync(integrationEvent.OrderId, "order.cancelled",
            order => new { orderId = order.Id, reason = order.RejectReasonLabel ?? order.CancelReasonId }, ct);

    public Task HandleAsync(OrderExpired integrationEvent, CancellationToken ct)
        => PublishAsync(integrationEvent.OrderId, "order.expired", order => new { orderId = order.Id }, ct);

    internal async Task PublishCourierUpdateAsync(DomainOrder order, CancellationToken ct)
    {
        try
        {
            await PublishRestaurantAsync(order.RestaurantId, "order.updated", order.ToDto(), ct);
        }
        catch (RedisException error)
        {
            LogUndelivered(order.Id, error.GetType().Name);
        }
    }

    private ValueTask PublishRestaurantAsync(Guid restaurantId, string eventName, object data, CancellationToken ct)
        => bus.PublishAsync(RealtimeChannels.Restaurant(restaurantId),
            new RealtimeEvent(eventName, JsonSerializer.SerializeToElement(data, Web)), ct);

    private async Task PublishAsync(Guid orderId, string restaurantEvent, Func<DomainOrder, object> restaurantData,
        CancellationToken ct, string customerEvent = "status")
    {
        var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(value => value.Id == orderId, ct);
        if (order is null)
        {
            return;
        }

        try
        {
            if (order.PayMethod != DomainOrder.Online || order.PaidPaymentId is not null)
            {
                await PublishRestaurantAsync(order.RestaurantId, restaurantEvent, restaurantData(order), ct);
            }

            await bus.PublishAsync(RealtimeChannels.Order(order.Id), new RealtimeEvent(customerEvent,
                JsonSerializer.SerializeToElement(new
                {
                    status = order.Status.ToContract(),
                    step = order.Step,
                    etaMin = order.EtaMin,
                    etaMax = order.EtaMax,
                }, Web)), ct);
        }
        catch (RedisException error)
        {
            // The client will re-read on the next connection; nothing here is worth retrying forever.
            LogUndelivered(orderId, error.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Realtime frame for order {OrderId} was not delivered ({ErrorType})")]
    private partial void LogUndelivered(Guid orderId, string errorType);
}
