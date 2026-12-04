// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Infrastructure.Admins;

/// <summary>Section "Admin". Both values come only from the environment (Admin__BootstrapPhone, Admin__BootstrapPassword).</summary>
public sealed class AdminOptions
{
    public const string Section = "Admin";

    /// <summary>Phone of the first admin. Used only while no admin exists; ignored (with a warning) afterwards.</summary>
    public string? BootstrapPhone { get; set; }

    /// <summary>Password of the first admin; must meet <see cref="AdminPasswordPolicy"/>. Never logged.</summary>
    public string? BootstrapPassword { get; set; }
}

/// <summary>
/// PBKDF2-HMAC-SHA256, 600,000 iterations, 16-byte salt from RandomNumberGenerator, 32-byte hash.
/// Format "v1$600000$&lt;salt b64&gt;$&lt;hash b64&gt;"; Verify reads the iteration count from the hash and compares
/// with CryptographicOperations.FixedTimeEquals. A malformed hash verifies false, never throws.
/// </summary>
public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    public const int Iterations = 600_000;
    public const string Version = "v1";

    public string Hash(string password) => throw new NotImplementedException();

    public bool Verify(string password, string passwordHash) => throw new NotImplementedException();
}

public sealed class AdminUserRepository(IdentityDbContext db) : IAdminUserRepository
{
    public Task<AdminUser?> GetByPhoneAsync(PhoneNumber phone, CancellationToken ct) => throw new NotImplementedException();

    public Task<AdminUser?> GetByIdAsync(Guid id, CancellationToken ct) => throw new NotImplementedException();

    public Task<bool> AnyAsync(CancellationToken ct) => throw new NotImplementedException();

    public void Add(AdminUser admin) => throw new NotImplementedException();
}

/// <summary>
/// Like the OTP attempt gate: raw SQL on its own context from the factory, committed at once, so a rolled
/// back sign-in still counts. 5 failures set locked_until = now + 15 min; success resets the row.
/// </summary>
public sealed class AdminLockout(IDbContextFactory<IdentityDbContext> contexts) : IAdminLockout
{
    public Task<bool> IsLockedAsync(Guid adminId, DateTimeOffset now, CancellationToken ct) => throw new NotImplementedException();

    public Task RecordFailureAsync(Guid adminId, DateTimeOffset now, CancellationToken ct) => throw new NotImplementedException();

    public Task ResetAsync(Guid adminId, CancellationToken ct) => throw new NotImplementedException();
}

/// <summary>Adds to the scoped IdentityDbContext, so the entry commits with the command (or not at all).</summary>
public sealed class AuditLog(IdentityDbContext db) : IAuditLog
{
    public void Record(AuditEntry entry) => throw new NotImplementedException();
}

/// <summary>Tokens from ITokenService (random, 256 bits); only their keyed hash is stored. Redeem is a conditional UPDATE.</summary>
public sealed class AdminSetupTokens(IdentityDbContext db, ITokenService tokens) : IAdminSetupTokens
{
    public Task<string> IssueAsync(Guid adminId, DateTimeOffset now, CancellationToken ct) => throw new NotImplementedException();

    public Task<Guid?> RedeemAsync(string token, DateTimeOffset now, CancellationToken ct) => throw new NotImplementedException();
}

/// <summary>Active admin (matched through the user's phone) holding the permission; null permission = any active admin.</summary>
public sealed class AdminPermissionChecker(IdentityDbContext db) : IPermissionChecker
{
    public Task<bool> HasAsync(Guid userId, string? permission, CancellationToken ct) => throw new NotImplementedException();
}

/// <summary>
/// At start-up: when no admin exists and both bootstrap values are set, creates the first admin with every
/// permission and the hashed password, and writes an audit entry. When an admin exists, logs a warning that
/// the bootstrap values are ignored (never their contents). An invalid value fails start-up.
/// </summary>
public sealed class AdminBootstrapper(IServiceScopeFactory scopes, IOptions<AdminOptions> options, TimeProvider clock, ILogger<AdminBootstrapper> logger)
    : IHostedService
{
    /// <returns>True when it created the first admin. Public for tests.</returns>
    public Task<bool> RunOnceAsync(CancellationToken ct) => throw new NotImplementedException();

    public Task StartAsync(CancellationToken cancellationToken) => RunOnceAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
