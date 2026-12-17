// TDD skeleton (E8)
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Payments.Contracts;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>Adapts the payment module's availability contract to the checkout policy.</summary>
public sealed class PaymentAvailability(IPaymentMethods methods) : IPaymentAvailability
{
    public Task<bool> AllowsOnlineAsync(Guid restaurantId, CancellationToken ct) => methods.OnlineAvailableAsync(ct);
}
