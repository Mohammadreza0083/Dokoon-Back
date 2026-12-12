// TDD skeleton (E8)
using Dokoon.Modules.Payments.Domain.Payments;

namespace Dokoon.Modules.Payments.Infrastructure;

internal sealed class PaymentStore
{
    public Task<Payment?> FindAsync(string kind, string providerRef, CancellationToken ct) => throw new NotImplementedException();
}
