// TDD skeleton (E6)
namespace Dokoon.BuildingBlocks.Infrastructure.Realtime;

public sealed record RealtimeEvent(string Event, System.Text.Json.JsonElement Data);

public interface IRealtimeBus
{
    ValueTask PublishAsync(string channel, RealtimeEvent message, CancellationToken ct);
    IAsyncEnumerable<RealtimeEvent> Subscribe(string channel, CancellationToken ct);
}
