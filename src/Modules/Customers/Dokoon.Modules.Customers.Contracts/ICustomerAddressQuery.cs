using Dokoon.SharedKernel;

namespace Dokoon.Modules.Customers.Contracts;

/// <summary>What ordering (B-32) copies into an order: a snapshot, so later edits do not change old orders.</summary>
public sealed record CustomerAddressSnapshot(
    Guid Id, string Title, string FullText, string? Plaque, string? Unit, GeoPoint Location, string RecipientName, string RecipientPhone, Guid CityId);

public interface ICustomerAddressQuery
{
    /// <returns>The live address if <paramref name="userId"/> owns it; otherwise null (never another customer's).</returns>
    Task<CustomerAddressSnapshot?> GetOwnedAsync(Guid addressId, Guid userId, CancellationToken ct);
}
