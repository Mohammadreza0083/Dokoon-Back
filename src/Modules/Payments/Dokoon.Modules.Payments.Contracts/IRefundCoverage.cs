namespace Dokoon.Modules.Payments.Contracts;

public interface IRefundCoverage
{
    Task<bool> IsFullyRefundedAsync(Guid paymentId, Guid orderId, CancellationToken ct);
}
