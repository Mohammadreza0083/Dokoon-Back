// TDD skeleton (E7)
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class OrderDispatchInfoReader : IOrderDispatchInfo
{
    public Task<OrderDispatchInfo?> GetAsync(Guid orderId, CancellationToken ct) => throw new NotImplementedException();
}
