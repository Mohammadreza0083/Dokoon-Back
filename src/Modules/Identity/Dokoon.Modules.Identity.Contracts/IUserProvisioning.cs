// TDD skeleton (E5)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Contracts;

public interface IUserProvisioning
{
    Task<Result<Guid>> EnsureUserAsync(PhoneNumber phone, CancellationToken ct);
}
