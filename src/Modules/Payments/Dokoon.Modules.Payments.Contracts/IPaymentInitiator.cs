// TDD skeleton (E8)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Contracts;

public sealed record PaymentStartRequest(Guid OrderId, Guid CustomerUserId, long AmountToman, DateTimeOffset ExpiresAt, string? CustomerPhone);
public sealed record PaymentStarted(Guid PaymentId, string Provider, string RedirectUrl, DateTimeOffset ExpiresAt);

public interface IPaymentInitiator
{
    Task<Result<PaymentStarted>> StartAsync(PaymentStartRequest request, CancellationToken ct);
}
