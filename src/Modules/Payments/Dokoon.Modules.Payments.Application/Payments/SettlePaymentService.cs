// TDD skeleton (E8)
namespace Dokoon.Modules.Payments.Application.Payments;

public interface ISettlePayment
{
    Task SettleAsync(Guid paymentId, CancellationToken ct);
}

public sealed class SettlePaymentService : ISettlePayment
{
    public Task SettleAsync(Guid paymentId, CancellationToken ct) => throw new NotImplementedException();
}
