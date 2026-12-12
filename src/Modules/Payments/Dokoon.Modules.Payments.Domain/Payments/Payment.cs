// TDD skeleton (E8)
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Domain.Payments;

public enum PaymentStatus { Initiated, Succeeded, Failed, Expired }

public sealed class Payment : AggregateRoot<Guid>
{
    public Guid OrderId { get; private set; }
    public Guid CustomerUserId { get; private set; }
    public long AmountToman { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public string? ProviderRef { get; private set; }
    public string? RefNumber { get; private set; }
    public string? CardMask { get; private set; }
    public string? FailureReason { get; private set; }
    public PaymentStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? SettledAt { get; private set; }

    public static Payment Initiate(Guid orderId, Guid customerUserId, long amountToman, string kind, DateTimeOffset expiresAt, DateTimeOffset now)
        => throw new NotImplementedException();

    public void Attach(string providerRef) => throw new NotImplementedException();

    public Result Succeed(GatewayVerification v, DateTimeOffset now) => throw new NotImplementedException();

    public void Fail(string reason, DateTimeOffset now) => throw new NotImplementedException();

    public void Expire(DateTimeOffset now) => throw new NotImplementedException();
}
