using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

public sealed class AdminCustomerDirectory(IdentityDbContext db) : IAdminCustomerDirectory
{
    public Task<Guid?> FindByMobileAsync(string mobile, CancellationToken ct)
        => db.Users.Where(user => user.Status != UserStatus.Deleted && user.Phone == mobile)
            .Select(user => (Guid?)user.Id).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, string>> GetMaskedMobilesAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
        => await db.Users.Where(user => ids.Contains(user.Id) && user.Status != UserStatus.Deleted)
            .Select(user => new { user.Id, user.Phone })
            .ToDictionaryAsync(user => user.Id, user => Mask(user.Phone), ct);

    private static string Mask(string value) => value.Length == 11 ? value[..4] + "***" + value[^4..] : string.Empty;
}
