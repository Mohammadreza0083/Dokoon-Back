using Dokoon.SharedKernel;

namespace Dokoon.Modules.Customers.Contracts;

public sealed record CustomerContactSnapshot(string? Name, string Phone);

public interface ICustomerContactQuery
{
    /// <summary>Reads the optional profile name and verified login phone of an active customer.</summary>
    Task<Result<CustomerContactSnapshot>> GetAsync(Guid userId, CancellationToken ct);
}
