using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Application.Admins;

/// <summary>PBKDF2-SHA256, 600,000 iterations, 16-byte random salt, versioned format "v1$iter$salt$hash"; fixed-time compare.</summary>
public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string passwordHash);
}

public interface IAdminUserRepository
{
    Task<AdminUser?> GetByPhoneAsync(PhoneNumber phone, CancellationToken ct);
    Task<AdminUser?> GetByIdAsync(Guid id, CancellationToken ct);
    Task<AdminUser?> GetByEmailAsync(string email, CancellationToken ct);
    Task<bool> AnyAsync(CancellationToken ct);
    void Add(AdminUser admin);
}

/// <summary>
/// Password failures, counted and committed on their own connection (like the OTP attempt gate), so the
/// rollback of a failed sign-in never resets them. 5 failures in a row lock for 15 minutes.
/// </summary>
public interface IAdminLockout
{
    Task<bool> IsLockedAsync(Guid adminId, DateTimeOffset now, CancellationToken ct);
    Task<DateTimeOffset?> GetLockedUntilAsync(Guid adminId, DateTimeOffset now, CancellationToken ct);
    Task RecordFailureAsync(Guid adminId, DateTimeOffset now, CancellationToken ct);
    Task ResetAsync(Guid adminId, CancellationToken ct);
}

/// <summary>Adds an entry to the current command's transaction. Rows are insert-only for the application role.</summary>
public interface IAuditLog
{
    void Record(AuditEntry entry);
}

/// <summary>One-time, 10-minute tokens that only allow setting the first password. Stored as hashes.</summary>
public interface IAdminSetupTokens
{
    Task<string> IssueAsync(Guid adminId, DateTimeOffset now, CancellationToken ct);

    /// <returns>The admin id once; null when unknown, used or expired.</returns>
    Task<Guid?> RedeemAsync(string token, DateTimeOffset now, CancellationToken ct);
}
