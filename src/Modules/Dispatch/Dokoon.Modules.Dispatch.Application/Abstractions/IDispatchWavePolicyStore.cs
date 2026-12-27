using Dokoon.Modules.Dispatch.Domain.Jobs;

namespace Dokoon.Modules.Dispatch.Application.Abstractions;

public interface IDispatchWavePolicyStore
{
    Task<DispatchWavePolicy> ReadAsync(CancellationToken ct);
    Task WriteAsync(DispatchWavePolicy policy, Guid actorUserId, DateTimeOffset now, string reason, CancellationToken ct);
}
