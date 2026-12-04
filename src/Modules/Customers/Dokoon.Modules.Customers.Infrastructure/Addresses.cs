// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Customers.Domain.Addresses;
using Dokoon.Modules.Customers.Infrastructure.Persistence;

namespace Dokoon.Modules.Customers.Infrastructure;

public sealed class AddressRepository(CustomersDbContext db) : IAddressRepository
{
    /// <summary><c>pg_advisory_xact_lock</c> on a key derived from the user id; released at commit or rollback.</summary>
    public Task LockOwnerAsync(Guid userId, CancellationToken ct) => throw new NotImplementedException();

    public Task<int> CountLiveAsync(Guid userId, CancellationToken ct) => throw new NotImplementedException();

    public Task<IReadOnlyList<Address>> ListAsync(Specification<Address> specification, CancellationToken ct) => throw new NotImplementedException();

    public void Add(Address address) => throw new NotImplementedException();
}

/// <summary>For ordering (B-32), through <c>OwnedAddressSpec</c>.</summary>
public sealed class CustomerAddressQuery(CustomersDbContext db) : ICustomerAddressQuery
{
    public Task<CustomerAddressSnapshot?> GetOwnedAsync(Guid addressId, Guid userId, CancellationToken ct) => throw new NotImplementedException();
}
