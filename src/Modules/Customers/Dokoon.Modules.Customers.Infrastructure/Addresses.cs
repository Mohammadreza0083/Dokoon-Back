using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Application.Addresses;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Customers.Domain.Addresses;
using Dokoon.Modules.Customers.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Customers.Infrastructure;

public sealed class AddressRepository(CustomersDbContext db) : IAddressRepository
{
    public async Task LockOwnerAsync(Guid userId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Address mutations require an active transaction.");
        }

        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(172833, hashtext({userId.ToString()}))", ct);
    }

    public Task<int> CountLiveAsync(Guid userId, CancellationToken ct)
        => db.Addresses.CountAsync(address => address.UserId == userId && address.DeletedAt == null, ct);

    public async Task<IReadOnlyList<Address>> ListAsync(Specification<Address> specification, CancellationToken ct)
    {
        var query = db.Database.CurrentTransaction is null ? db.Addresses.AsNoTracking() : db.Addresses.AsTracking();
        return await query.Apply(specification).ToListAsync(ct);
    }

    public void Add(Address address) => db.Addresses.Add(address);

    public async Task PurgeAsync(Guid userId, CancellationToken ct)
    {
        await LockOwnerAsync(userId, ct);
        await db.Addresses.Where(address => address.UserId == userId).ExecuteDeleteAsync(ct);
    }
}

/// <summary>For ordering (B-32), through <c>OwnedAddressSpec</c>.</summary>
public sealed class CustomerAddressQuery(CustomersDbContext db) : ICustomerAddressQuery
{
    public async Task<CustomerAddressSnapshot?> GetOwnedAsync(Guid addressId, Guid userId, CancellationToken ct)
    {
        var address = await db.Addresses.AsNoTracking().Apply(new OwnedAddressSpec(userId, addressId)).SingleOrDefaultAsync(ct);
        return address is null ? null : new CustomerAddressSnapshot(address.Id, address.Title, address.FullText, address.Plaque,
            address.Unit, address.Location, address.RecipientName, address.RecipientPhone, address.CityId);
    }
}
