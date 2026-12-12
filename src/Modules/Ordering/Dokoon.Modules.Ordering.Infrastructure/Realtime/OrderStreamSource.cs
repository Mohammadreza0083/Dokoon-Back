using System.Runtime.CompilerServices;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Ordering.Application.Realtime;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure.Realtime;

/// <summary>Maps the shared Redis bus to the Application port; nothing above knows Redis exists.</summary>
internal sealed class OrderStreamSource(IRealtimeBus bus) : IOrderStreamSource
{
    public Task<IOrderStreamSubscription> SubscribeOrderAsync(Guid orderId, CancellationToken ct)
        => SubscribeAsync(RealtimeChannels.Order(orderId), ct);

    public Task<IOrderStreamSubscription> SubscribeRestaurantAsync(Guid restaurantId, CancellationToken ct)
        => SubscribeAsync(RealtimeChannels.Restaurant(restaurantId), ct);

    private async Task<IOrderStreamSubscription> SubscribeAsync(string channel, CancellationToken ct)
        => new Subscription(await bus.SubscribeAsync(channel, ct));

    private sealed class Subscription(IRealtimeSubscription subscription) : IOrderStreamSubscription
    {
        public IAsyncEnumerable<RealtimeFrame> Frames => Map();

        public ValueTask DisposeAsync() => subscription.DisposeAsync();

        private async IAsyncEnumerable<RealtimeFrame> Map([EnumeratorCancellation] CancellationToken ct = default)
        {
            await foreach (var message in subscription.Events.WithCancellation(ct))
            {
                yield return new RealtimeFrame(message.Event, message.Data);
            }
        }
    }
}

/// <summary>The owned order as the SSE stream first shows it.</summary>
internal sealed class OrderStreamReader(OrderingDbContext db) : IOrderStreamReader
{
    public async Task<OrderStreamSnapshot?> SnapshotAsync(Guid orderId, Guid userId, CancellationToken ct)
    {
        var row = await db.Orders.AsNoTracking()
            .Where(order => order.Id == orderId && order.CustomerUserId == userId)
            .Select(order => new { order.Status, order.Step, order.EtaMin, order.EtaMax })
            .SingleOrDefaultAsync(ct);
        return row is null
            ? null
            : new OrderStreamSnapshot(row.Status.ToContract(), row.Step, row.EtaMin, row.EtaMax, row.Status.IsTerminal());
    }
}
