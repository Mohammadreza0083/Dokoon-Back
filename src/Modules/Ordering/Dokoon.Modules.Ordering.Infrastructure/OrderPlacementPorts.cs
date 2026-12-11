// TDD skeleton (E6)
using Dokoon.Modules.Ordering.Application.Checkout;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class OrderCheckoutEvaluator : IOrderCheckoutEvaluator
{
    public Task<Result<EvaluatedCheckout>> EvaluateAsync(Guid userId, CheckoutDraft draft, CancellationToken ct)
        => throw new NotImplementedException();
}

public sealed class OrderPlacementWriter : IOrderPlacementWriter
{
    public Task<string> NextNumberAsync(CancellationToken ct) => throw new NotImplementedException();

    public Task<Guid> AddAsync(OrderPlacement placement, CancellationToken ct) => throw new NotImplementedException();
}
