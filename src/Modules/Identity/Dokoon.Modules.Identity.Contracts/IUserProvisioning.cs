// TDD skeleton (E5)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Contracts;

public interface IUserProvisioning
{
    /// <summary>Finds or creates an active user for a normalized phone. Never revives a deleted or banned user.</summary>
    Task<Result<Guid>> EnsureUserAsync(PhoneNumber phone, CancellationToken ct);
}

public static class ProvisioningErrors
{
    /// <summary>The number exists but is banned or deleted: no detail, so it cannot be enumerated.</summary>
    public static readonly Error PhoneUnavailable = new("PHONE_UNAVAILABLE", "This number cannot be used.", ErrorKind.Conflict);
}
