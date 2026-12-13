using System.Text.Json;

namespace Dokoon.Modules.Dispatch.Application.Realtime;

/// <summary>One realtime frame as the transport sends it: {"event","data"}.</summary>
public sealed record CourierRealtimeFrame(string Event, JsonElement Data);

/// <summary>An open courier subscription, already attached to the channel when returned.</summary>
public interface ICourierStreamSubscription : IAsyncDisposable
{
    IAsyncEnumerable<CourierRealtimeFrame> Frames { get; }
}

/// <summary>The realtime bus behind an Application port, so endpoints never touch Redis.</summary>
public interface ICourierStreamSource
{
    Task<ICourierStreamSubscription> SubscribeAsync(Guid courierUserId, CancellationToken ct);
}
