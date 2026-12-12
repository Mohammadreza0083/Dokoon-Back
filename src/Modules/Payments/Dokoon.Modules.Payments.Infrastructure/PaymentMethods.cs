// TDD skeleton (E8)
using Dokoon.Modules.Payments.Contracts;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed class PaymentMethods : IPaymentMethods
{
    // Keep cash checkout operational until Task 1 implements gateway availability.
    public Task<bool> OnlineAvailableAsync(CancellationToken ct) => Task.FromResult(false);
}
