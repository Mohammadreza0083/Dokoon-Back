// TDD skeleton (E6)
namespace Dokoon.Modules.Ordering.Contracts;

public interface IActiveOrders
{
    Task<int> CountAsync(Guid userId, CancellationToken ct);
}
