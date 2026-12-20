using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Customers.Domain;
using Dokoon.Modules.Customers.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Customers.Infrastructure;

public sealed class CustomerContactQuery(CustomersDbContext db, IUserDirectory users) : ICustomerContactQuery
{
    public async Task<Result<CustomerContactSnapshot>> GetAsync(Guid userId, CancellationToken ct)
    {
        var phone = await users.PhoneOfAsync(userId, ct);
        if (phone is null)
        {
            return CustomerErrors.AccountDeleted;
        }

        var profile = await db.Profiles.AsNoTracking().Where(profile => profile.Id == userId)
            .Select(profile => new { profile.Name, profile.DeletedAt })
            .SingleOrDefaultAsync(ct);

        return profile?.DeletedAt is not null
            ? CustomerErrors.AccountDeleted
            : new CustomerContactSnapshot(profile?.Name, phone);
    }
}
