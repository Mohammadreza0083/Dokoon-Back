// TDD skeleton (E8)
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class OrderPaymentViewReader : IOrderPaymentView
{
    public Task<IReadOnlyList<OrderPaymentView>> GetAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
        => throw new NotImplementedException();
}
