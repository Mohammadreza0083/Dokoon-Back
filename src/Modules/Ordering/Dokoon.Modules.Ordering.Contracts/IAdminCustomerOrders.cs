namespace Dokoon.Modules.Ordering.Contracts;

public sealed record AdminCustomerOrderTotals(int Count, long TotalSpent);
public sealed record AdminCustomerOrder(Guid Id, string Number, string RestaurantName, string StatusLabel, long Total,
    DateTimeOffset CreatedAt);

public interface IAdminCustomerOrders
{
    Task<IReadOnlyDictionary<Guid, AdminCustomerOrderTotals>> TotalsAsync(IReadOnlyList<Guid> ids, Guid? scopedCity, CancellationToken ct);
    Task<IReadOnlyList<AdminCustomerOrder>> ListAsync(Guid customerId, Guid? scopedCity, Guid? afterOrderId,
        int count, CancellationToken ct);
}
