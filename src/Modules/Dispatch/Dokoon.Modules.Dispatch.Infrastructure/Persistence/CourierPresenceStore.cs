// TDD skeleton (E7)
using Dokoon.Modules.Dispatch.Application.Presence;
using Dokoon.Modules.Dispatch.Domain.Presence;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;


public sealed class CourierPresenceStore : ICourierPresenceStore
{
    public Task<CourierPresence?> GetAsync(Guid userId, CancellationToken ct) => throw new NotImplementedException();

    public void Add(CourierPresence p) => throw new NotImplementedException();

    public Task SaveAsync(CancellationToken ct) => throw new NotImplementedException();
}
