// TDD skeleton (E6)
using Dokoon.Modules.Ordering.Application.CustomerOrders;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class CustomerOrderStore : ICustomerOrderStore
{
    public Task<CustomerOrderForChanges?> GetOwnedAsync(Guid orderId, Guid userId, CancellationToken ct)
        => throw new NotImplementedException();

    public Task<Result<CustomerOrderChange>> CancelAsync(Guid orderId, Guid userId, string reasonId, string? text,
        DateTimeOffset at, CancellationToken ct) => throw new NotImplementedException();

    public Task<Guid> AddRatingAsync(OrderRating rating, CancellationToken ct) => throw new NotImplementedException();

    public Task<Guid> AddReportAsync(OrderReport report, CancellationToken ct) => throw new NotImplementedException();
}
