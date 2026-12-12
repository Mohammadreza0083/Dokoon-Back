// TDD skeleton (E7)
using Dokoon.Modules.Dispatch.Domain.Jobs;

namespace Dokoon.Modules.Dispatch.Application.Abstractions;


public interface IDeliveryJobStore
{
    Task<DeliveryJob?> GetAsync(Guid orderId, CancellationToken ct);
    void Add(DeliveryJob job);
    Task SaveAsync(CancellationToken ct);
}
