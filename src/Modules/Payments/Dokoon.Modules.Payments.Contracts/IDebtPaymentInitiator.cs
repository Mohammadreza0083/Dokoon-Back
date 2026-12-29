using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Contracts;

public sealed record DebtPaymentStartRequest(Guid RestaurantId, Guid ManagerUserId, long AmountToman, string ReturnApp);

public interface IDebtPaymentInitiator
{
    Task<Result<PaymentStarted>> StartAsync(DebtPaymentStartRequest request, CancellationToken ct);
}
