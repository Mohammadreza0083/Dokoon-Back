// TDD skeleton (E8)
using Dokoon.Modules.Payments.Application.Abstractions;

namespace Dokoon.Modules.Payments.Infrastructure;

public sealed class PaymentAlerts : IPaymentAlerts
{
    public void Raise(string code, Guid subjectId) => throw new NotImplementedException();
}
