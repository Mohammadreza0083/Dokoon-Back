// TDD skeleton (E8)
using Dokoon.Modules.Payments.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Application.Payments;

public sealed class PaymentInitiator : IPaymentInitiator
{
    public Task<Result<PaymentStarted>> StartAsync(PaymentStartRequest request, CancellationToken ct)
        => throw new NotImplementedException();
}
