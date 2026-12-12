// TDD skeleton (E8)
namespace Dokoon.Modules.Identity.Contracts;

public interface IAdminAuditLog
{
    Task WriteAsync(Guid adminUserId, string action, string subjectId, CancellationToken ct);
}
