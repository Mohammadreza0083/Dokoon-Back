using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Infrastructure.Persistence;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

/// <summary>E3 T2: a no-tracking read of identity.users.</summary>
public sealed class UserDirectory(IdentityDbContext db) : IUserDirectory
{
    public Task<string?> PhoneOfAsync(Guid userId, CancellationToken ct)
    {
        _ = db;
        throw new NotImplementedException();
    }
}
