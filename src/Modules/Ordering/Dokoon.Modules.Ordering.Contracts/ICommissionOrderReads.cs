namespace Dokoon.Modules.Ordering.Contracts;

public sealed record OrderCommission(string Fulfillment, string? CourierMode, int Orders, long GrossTotal,
    long Commission, long LoghmechiCourierFees, long CourierCommission = 0);

public interface ICommissionOrderReads
{
    Task<IReadOnlyList<OrderCommission>> SummarizeAsync(Guid? cityId, Guid? restaurantId,
        DateTimeOffset from, DateTimeOffset until, CancellationToken ct);
}
