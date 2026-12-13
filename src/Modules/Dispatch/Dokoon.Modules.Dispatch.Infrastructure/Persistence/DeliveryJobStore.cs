// TDD skeleton (E7)
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain.Jobs;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;


public sealed class DeliveryJobStore : IDeliveryJobStore
{
    public Task<DeliveryJob?> GetAsync(Guid orderId, CancellationToken ct) => throw new NotImplementedException();

    public void Add(DeliveryJob job) => throw new NotImplementedException();

    public Task SaveAsync(CancellationToken ct) => throw new NotImplementedException();
}
