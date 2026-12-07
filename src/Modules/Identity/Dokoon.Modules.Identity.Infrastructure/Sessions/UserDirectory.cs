using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

/// <summary>E3 T2: a no-tracking read of identity.users.</summary>
public sealed class UserDirectory(IdentityDbContext db) : IUserDirectory
{
    public Task<string?> PhoneOfAsync(Guid userId, CancellationToken ct)
        => db.Users.AsNoTracking().Where(u => u.Id == userId && u.Status == UserStatus.Active)
            .Select(u => u.Phone).SingleOrDefaultAsync(ct);
}
