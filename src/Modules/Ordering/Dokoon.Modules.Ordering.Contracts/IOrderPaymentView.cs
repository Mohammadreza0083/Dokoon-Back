// TDD skeleton (E8)
namespace Dokoon.Modules.Ordering.Contracts;

public sealed record OrderPaymentView(Guid OrderId, string Status, string PaymentStatus, Guid CustomerUserId, long Total, DateTimeOffset? PaymentDeadline);

public interface IOrderPaymentView
{
    Task<IReadOnlyList<OrderPaymentView>> GetAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct);
}
