using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Infrastructure.Admins;

/// <summary>Section "Admin". The values come only from the environment (Admin__BootstrapPhone, Admin__BootstrapPassword, ...).</summary>
public sealed class AdminOptions
{
    public const string Section = "Admin";

    /// <summary>Phone of the first admin. Used only while no admin exists; ignored (with a warning) afterwards.</summary>
    public string? BootstrapPhone { get; set; }

    /// <summary>Password of the first admin; must meet <see cref="AdminPasswordPolicy"/>. Never logged.</summary>
    public string? BootstrapPassword { get; set; }

    /// <summary>Optional name of the first admin in the panel.</summary>
    public string? BootstrapName { get; set; }

    /// <summary>Optional sign-in email of the first admin; the phone always works.</summary>
    public string? BootstrapEmail { get; set; }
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

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return string.Join('$', Version, Iterations.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(salt), Convert.ToBase64String(hash));
    }

    public bool Verify(string password, string passwordHash)
    {
        if (password is null || passwordHash is null || passwordHash.Length > 256)
        {
            return false;
        }

        var parts = passwordHash.Split('$');
        if (parts.Length != 4 || parts[0] != Version ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var iterations) ||
            iterations != Iterations)
        {
            return false;
        }

        Span<byte> salt = stackalloc byte[16];
        Span<byte> expected = stackalloc byte[32];
        if (!Convert.TryFromBase64String(parts[2], salt, out var saltLength) || saltLength != salt.Length ||
            !Convert.TryFromBase64String(parts[3], expected, out var keyLength) || keyLength != expected.Length)
        {
            return false;
        }

        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(hash, expected);
    }
}

/// <remarks>
/// Reads outside a transaction are not tracked. Otherwise an authorization check made earlier in the request would
/// leave its copy in the change tracker, and the locked read inside the command would answer that stale copy.
/// </remarks>
public sealed class AdminUserRepository(IdentityDbContext db) : IAdminUserRepository
{
    public async Task<AdminUser?> GetByPhoneAsync(PhoneNumber phone, CancellationToken ct)
        => db.Database.CurrentTransaction is null
            ? await db.AdminUsers.AsNoTracking().SingleOrDefaultAsync(admin => admin.Phone == phone.Value, ct)
            : (await db.AdminUsers.FromSql($"SELECT * FROM identity.admin_users WHERE phone = {phone.Value} FOR UPDATE").ToListAsync(ct)).SingleOrDefault();

    public async Task<AdminUser?> GetByIdAsync(Guid id, CancellationToken ct)
        => db.Database.CurrentTransaction is null
            ? await db.AdminUsers.AsNoTracking().SingleOrDefaultAsync(admin => admin.Id == id, ct)
            : (await db.AdminUsers.FromSql($"SELECT * FROM identity.admin_users WHERE id = {id} FOR UPDATE").ToListAsync(ct)).SingleOrDefault();

    public async Task<AdminUser?> GetByEmailAsync(string email, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(email);
        var normalized = email.Trim().ToLowerInvariant();
        return db.Database.CurrentTransaction is null
            ? await db.AdminUsers.AsNoTracking().SingleOrDefaultAsync(admin => admin.Email == normalized, ct)
            : (await db.AdminUsers.FromSql($"SELECT * FROM identity.admin_users WHERE email = {normalized} FOR UPDATE").ToListAsync(ct)).SingleOrDefault();
    }

    public Task<bool> AnyAsync(CancellationToken ct) => db.AdminUsers.AnyAsync(ct);

    public void Add(AdminUser admin) => db.AdminUsers.Add(admin);
}

/// <summary>
/// Like the OTP attempt gate: raw SQL on its own context from the factory, committed at once, so a rolled
/// back sign-in still counts. 5 failures set locked_until = now + 15 min; success resets the row.
/// </summary>
public sealed class AdminLockout(IDbContextFactory<IdentityDbContext> contexts) : IAdminLockout
{
    public async Task<bool> IsLockedAsync(Guid adminId, DateTimeOffset now, CancellationToken ct)
        => await GetLockedUntilAsync(adminId, now, ct) is not null;

    public async Task<DateTimeOffset?> GetLockedUntilAsync(Guid adminId, DateTimeOffset now, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        return await db.Set<AdminLockoutRow>().Where(row => row.AdminId == adminId && row.LockedUntil > now)
            .Select(row => row.LockedUntil).SingleOrDefaultAsync(ct);
    }

    public async Task RecordFailureAsync(Guid adminId, DateTimeOffset now, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var nextLock = now + AdminPasswordPolicy.LockDuration;
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO identity.admin_lockouts AS attempts (admin_id, failures, locked_until)
            VALUES ({adminId}, 1, NULL)
            ON CONFLICT (admin_id) DO UPDATE SET
                failures = CASE WHEN attempts.locked_until <= {now} THEN 1 ELSE attempts.failures + 1 END,
                locked_until = CASE WHEN attempts.locked_until IS NULL AND attempts.failures + 1 >= {AdminPasswordPolicy.MaxFailures}
                    THEN {nextLock} ELSE NULL END
            WHERE attempts.locked_until IS NULL OR attempts.locked_until <= {now}
            """, ct);
    }

    public async Task ResetAsync(Guid adminId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await db.Set<AdminLockoutRow>().Where(row => row.AdminId == adminId).ExecuteDeleteAsync(ct);
    }
}

/// <summary>Adds to the scoped IdentityDbContext, so the entry commits with the command (or not at all).</summary>
public sealed class AuditLog(IdentityDbContext db) : IAuditLog
{
    public void Record(AuditEntry entry) => db.AuditEntries.Add(entry);
}

/// <summary>Tokens from ITokenService (random, 256 bits); only their keyed hash is stored. Redeem is a conditional UPDATE.</summary>
public sealed class AdminSetupTokens(IdentityDbContext db, ITokenService tokens) : IAdminSetupTokens
{
    public Task<string> IssueAsync(Guid adminId, DateTimeOffset now, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var token = tokens.NewToken();
        db.Set<AdminSetupTokenRow>().Add(new AdminSetupTokenRow
        {
            TokenHash = tokens.Hash(token),
            AdminId = adminId,
            ExpiresAt = now + AdminPasswordPolicy.SetupTokenLifetime,
        });
        return Task.FromResult(token);
    }

    public async Task<Guid?> RedeemAsync(string token, DateTimeOffset now, CancellationToken ct)
    {
        var hash = tokens.Hash(token);
        var rows = await db.Database.SqlQuery<Guid>($"""
            UPDATE identity.admin_setup_tokens SET used_at = {now}
            WHERE token_hash = {hash} AND used_at IS NULL AND expires_at > {now}
            RETURNING admin_id AS "Value"
            """).ToListAsync(ct);
        return rows.Count == 0 ? null : rows.Single();
    }
}

/// <summary>Active admin (matched through the user's phone) holding the permission; null permission = any active admin.</summary>
public sealed class AdminPermissionChecker(IdentityDbContext db) : IPermissionChecker
{
    public Task<bool> HasAsync(Guid userId, string? permission, CancellationToken ct)
        => (from user in db.Users
            join admin in db.AdminUsers on user.Phone equals admin.Phone
            where user.Id == userId && user.Status == UserStatus.Active && admin.IsActive
                && (permission == null || EF.Property<List<string>>(admin, "_permissions").Contains(permission))
            select admin.Id).AnyAsync(ct);
}

/// <summary>
/// At start-up: when no admin exists and both bootstrap values are set, creates the first admin with every
/// permission and the hashed password, and writes an audit entry. When an admin exists, logs a warning that
/// the bootstrap values are ignored (never their contents). An invalid value fails start-up.
/// </summary>
public sealed partial class AdminBootstrapper(IServiceScopeFactory scopes, IOptions<AdminOptions> options, TimeProvider clock, ILogger<AdminBootstrapper> logger)
    : IHostedService
{
    /// <returns>True when it created the first admin. Public for tests.</returns>
    public async Task<bool> RunOnceAsync(CancellationToken ct)
    {
        var phone = options.Value.BootstrapPhone;
        var password = options.Value.BootstrapPassword;
        if ((string.IsNullOrWhiteSpace(phone) || phone == "CHANGE_ME") &&
            (string.IsNullOrEmpty(password) || password == "CHANGE_ME"))
        {
            return false;
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(172834, 1)", ct);
        var admins = scope.ServiceProvider.GetRequiredService<IAdminUserRepository>();
        var parsedPhone = PhoneNumber.Create(phone);
        if (await admins.AnyAsync(ct))
        {
            // An installation bootstrapped before the panel had roles: its first admin could not open the panel.
            if (parsedPhone.IsSuccess && await admins.GetByPhoneAsync(parsedPhone.Value, ct) is { } first
                && await AssignSuperAsync(scope.ServiceProvider, first, ct))
            {
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            else
            {
                LogBootstrapIgnored(logger);
            }

            return false;
        }

        if (parsedPhone.IsFailure || password is null || password.Length is < AdminPasswordPolicy.MinLength or > AdminPasswordPolicy.MaxLength)
        {
            throw new InvalidOperationException("The admin bootstrap phone or password is invalid.");
        }

        var now = clock.GetUtcNow();
        var admin = AdminUser.Create(parsedPhone.Value, AdminPermissions.All, null, now).Value;
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        admin.SetPasswordHash(hasher.Hash(password), now);
        admins.Add(admin);
        await AssignSuperAsync(scope.ServiceProvider, admin, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    private async Task<bool> AssignSuperAsync(IServiceProvider services, AdminUser admin, CancellationToken ct)
    {
        var name = Setting(options.Value.BootstrapName);
        var email = Setting(options.Value.BootstrapEmail);
        if (name is { Length: > 60 } || email is not null && (email.Length > 254 || !MailAddress.TryCreate(email, out var address)
            || !string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("The admin bootstrap name or email is invalid.");
        }

        if (email is not null && await services.GetRequiredService<IAdminUserRepository>().GetByEmailAsync(email, ct) is { } owner
            && owner.Id != admin.Id)
        {
            throw new InvalidOperationException("The admin bootstrap email belongs to another admin.");
        }

        if (!admin.AssignBootstrapSuper(name, email))
        {
            return false;
        }

        services.GetRequiredService<IAuditLog>()
            .Record(AuditEntry.Record(null, AuditActions.AdminBootstrapped, "admin", admin.Id.ToString(), null, clock.GetUtcNow()));
        return true;
    }

    private static string? Setting(string? value)
        => string.IsNullOrWhiteSpace(value) || value == "CHANGE_ME" ? null : value.Trim();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Admin bootstrap settings were ignored because an admin already exists")]
    private static partial void LogBootstrapIgnored(ILogger logger);

    public Task StartAsync(CancellationToken cancellationToken) => RunOnceAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
