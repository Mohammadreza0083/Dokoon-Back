using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Customers.Domain.Addresses;

namespace Dokoon.Modules.Customers.Application.Addresses;

/// <summary>
/// IDOR guard: every address read goes through a specification that requires the owner. A page of the
/// customer's live addresses, newest first.
/// </summary>
public sealed class OwnedAddressesSpec : Specification<Address>
{
    public OwnedAddressesSpec(Guid userId, PageRequest page)
    {
        ArgumentNullException.ThrowIfNull(page);
        Where(a => a.UserId == userId && a.DeletedAt == null);
        PageNewestFirst(a => a.CreatedAt, a => a.Id, page);
    }
}

/// <summary>One live address, only if the given user owns it.</summary>
public sealed class OwnedAddressSpec : Specification<Address>
{
    public OwnedAddressSpec(Guid userId, Guid addressId)
    {
        Where(a => a.Id == addressId && a.UserId == userId && a.DeletedAt == null);
        Limit(1);
    }
}
