// TDD skeleton (E8)
using Dokoon.Modules.Identity.Contracts;

namespace Dokoon.Modules.Identity.Infrastructure.Admins;

public sealed class AdminAuditLog : IAdminAuditLog
{
    public Task WriteAsync(Guid adminUserId, string action, string subjectId, CancellationToken ct)
        => throw new NotImplementedException();
}
