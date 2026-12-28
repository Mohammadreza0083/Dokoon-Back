// TDD skeleton (E8)
namespace Dokoon.Modules.Ordering.Contracts;

public sealed record OrderPaymentView(Guid OrderId, string Status, string PaymentStatus, Guid CustomerUserId, long Total, DateTimeOffset? PaymentDeadline,
    Guid? CityId = null, string? Number = null, Guid? AppliedPaymentId = null,
    long GrossTotal = 0, decimal CommissionPercent = 0, long? CommissionBase = null);

public interface IOrderPaymentView
{
    Task<IReadOnlyList<OrderPaymentView>> GetAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct);
}

public sealed record CashPaymentOrder(Guid Id, string Number, string PaymentStatus, long Total, DateTimeOffset PlacedAt);
public sealed record CashPaymentCursor(DateTimeOffset PlacedAt, Guid Id);

public interface IAdminCashPayments
{
    Task<IReadOnlyList<CashPaymentOrder>> ListAsync(Guid? cityId, string? orderNumber, CashPaymentCursor? before, int take,
        CancellationToken ct);
    Task<CashPaymentOrder?> FindAsync(Guid id, Guid? cityId, CancellationToken ct);
}
