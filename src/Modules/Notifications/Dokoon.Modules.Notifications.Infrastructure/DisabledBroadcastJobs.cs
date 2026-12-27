using Dokoon.Modules.Notifications.Application.Broadcasts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Notifications.Infrastructure;

public sealed class DisabledBroadcastJobs : IAdminBroadcastJobs
{
    private static readonly Error Unavailable = new("BROADCAST_UNAVAILABLE",
        "Notification broadcast delivery is disabled.", ErrorKind.ServiceUnavailable);

    public Task<Result<BroadcastJob>> QueueAsync(Guid actorUserId, BroadcastInput input, CancellationToken ct)
        => Task.FromResult<Result<BroadcastJob>>(Unavailable);

    public Task<BroadcastJob?> FindAsync(Guid id, Guid? cityId, CancellationToken ct)
        => Task.FromResult<BroadcastJob?>(null);
}
