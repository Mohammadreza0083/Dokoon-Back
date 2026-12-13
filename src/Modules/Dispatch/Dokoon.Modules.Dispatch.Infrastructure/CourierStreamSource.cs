using System.Runtime.CompilerServices;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Dispatch.Application.Realtime;

namespace Dokoon.Modules.Dispatch.Infrastructure;

/// <summary>Maps the shared Redis bus to the Application port; nothing above knows Redis exists.</summary>
public sealed class CourierStreamSource(IRealtimeBus bus) : ICourierStreamSource
{
    public async Task<ICourierStreamSubscription> SubscribeAsync(Guid courierUserId, CancellationToken ct)
        => new Subscription(await bus.SubscribeAsync(RealtimeChannels.Courier(courierUserId), ct));

    private sealed class Subscription(IRealtimeSubscription subscription) : ICourierStreamSubscription
    {
        public IAsyncEnumerable<CourierRealtimeFrame> Frames => Map();

        public ValueTask DisposeAsync() => subscription.DisposeAsync();

        private async IAsyncEnumerable<CourierRealtimeFrame> Map([EnumeratorCancellation] CancellationToken ct = default)
        {
            await foreach (var message in subscription.Events.WithCancellation(ct))
            {
                yield return new CourierRealtimeFrame(message.Event, message.Data);
            }
        }
    }
}
