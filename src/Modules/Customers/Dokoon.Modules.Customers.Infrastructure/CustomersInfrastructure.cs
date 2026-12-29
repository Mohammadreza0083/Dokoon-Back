using System.Security.Cryptography;
using System.Text;
using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Application.Deletion;
using Dokoon.Modules.Customers.Domain.Devices;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.Modules.Customers.Infrastructure.Persistence;
using Mediator;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dokoon.Modules.Customers.Infrastructure;

public sealed class CustomerProfileRepository(CustomersDbContext db, IReferralCodeGenerator codes, TimeProvider clock) : ICustomerProfileRepository
{
    /// <summary>INSERT ... ON CONFLICT (id) DO NOTHING, then load; retries a new code on a referral-code collision.</summary>
    public async Task<CustomerProfile> GetOrCreateAsync(Guid userId, CancellationToken ct)
    {
        var writable = db.Database.CurrentTransaction is not null;
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var profile = writable
                ? (await db.Profiles.FromSql($"SELECT * FROM customers.profiles WHERE id = {userId} FOR UPDATE").ToListAsync(ct)).SingleOrDefault()
                : await db.Profiles.SingleOrDefaultAsync(profile => profile.Id == userId, ct);
            if (profile is not null)
            {
                return profile;
            }

            var code = codes.Next();
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO customers.profiles (id, referral_code, created_at)
                VALUES ({userId}, {code}, {clock.GetUtcNow()})
                ON CONFLICT DO NOTHING
                """, ct);
        }

        throw new InvalidOperationException("Unable to reserve a referral code.");
    }

    public Task<bool> ReferralCodeExistsAsync(string code, CancellationToken ct)
    {
        var normalized = code.ToUpperInvariant();
        return db.Profiles.AnyAsync(profile => profile.ReferralCode == normalized && profile.DeletedAt == null, ct);
    }

    public Task<IReadOnlyList<CustomerProfile>> DueForAnonymizationAsync(DateTimeOffset cutoff, int batchSize, CancellationToken ct)
        => ReadDueAsync(cutoff, batchSize, ct);

    private async Task<IReadOnlyList<CustomerProfile>> ReadDueAsync(DateTimeOffset cutoff, int batchSize, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            return await db.Profiles.FromSql($"""
                SELECT * FROM customers.profiles
                WHERE deleted_at <= {cutoff} AND anonymized_at IS NULL
                ORDER BY deleted_at, id LIMIT {batchSize} FOR UPDATE SKIP LOCKED
                """).ToListAsync(ct);
        }

        return await db.Profiles.Where(profile => profile.DeletedAt <= cutoff && profile.AnonymizedAt == null)
            .OrderBy(profile => profile.DeletedAt).ThenBy(profile => profile.Id).Take(batchSize).ToListAsync(ct);
    }
}

public sealed class CustomerSettingsRepository(CustomersDbContext db) : ICustomerSettingsRepository
{
    public async Task<CustomerSettings> GetOrCreateAsync(Guid userId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO customers.settings (id, notify_orders, notify_promos, notify_news)
            VALUES ({userId}, true, true, false)
            ON CONFLICT (id) DO NOTHING
            """, ct);

        return db.Database.CurrentTransaction is null
            ? await db.Settings.SingleAsync(settings => settings.Id == userId, ct)
            : (await db.Settings.FromSql($"SELECT * FROM customers.settings WHERE id = {userId} FOR UPDATE").ToListAsync(ct)).Single();
    }
}

public sealed class PushDeviceRepository(CustomersDbContext db) : IPushDeviceRepository
{
    public Task<PushDevice?> FindByTokenHashAsync(string tokenHash, CancellationToken ct)
        => db.Devices.SingleOrDefaultAsync(device => device.TokenHash == tokenHash, ct);

    public async Task<IReadOnlyList<PushDevice>> ForUserAsync(Guid userId, CancellationToken ct)
        => await db.Devices.Where(device => device.UserId == userId).ToListAsync(ct);

    public void Add(PushDevice device) => db.Devices.Add(device);
    public void Remove(PushDevice device) => db.Devices.Remove(device);

    public async Task LockRegistrationAsync(Guid userId, string tokenHash, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(172831, hashtext({tokenHash}))", ct);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(172832, hashtext({userId.ToString()}))", ct);
    }
}

/// <summary>8 characters from <see cref="Alphabet"/> (no 0/O/1/I/L), from RandomNumberGenerator only.</summary>
public sealed class ReferralCodeGenerator : IReferralCodeGenerator
{
    public const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    public const int Length = 8;

    public string Next() => RandomNumberGenerator.GetString(Alphabet, Length);
}

/// <summary>
/// HMAC-SHA256 (key "Customers:PushTokenHashKey", base64, at least 32 bytes) for lookup, and
/// Data Protection (purpose "Dokoon.Customers.PushToken.v1") for storage.
/// </summary>
public sealed class PushTokenProtector(IDataProtectionProvider protection, CustomersOptions options) : IPushTokenProtector
{
    public string Hash(string token)
    {
        var key = ReadKey(options.PushTokenHashKey);
        try
        {
            return Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(token)));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public string Protect(string token) => protection.CreateProtector("Dokoon.Customers.PushToken.v1").Protect(token);
    public string Unprotect(string cipher) => protection.CreateProtector("Dokoon.Customers.PushToken.v1").Unprotect(cipher);

    private static byte[] ReadKey(string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            try
            {
                var key = Convert.FromBase64String(value);
                if (key.Length >= 32)
                {
                    return key;
                }

                CryptographicOperations.ZeroMemory(key);
            }
            catch (FormatException)
            {
                // Configuration errors never include the value.
            }
        }

        throw new InvalidOperationException("Customers:PushTokenHashKey requires a base64 key of at least 32 bytes.");
    }
}

/// <summary>Until notifications (E9) and orders (E6) exist, every counter is zero and nobody has ordered.</summary>
public sealed class NoCustomerActivity : ICustomerActivity
{
    public Task<int> UnreadNotificationsAsync(Guid userId, CancellationToken ct) => Task.FromResult(0);
    public Task<int> ActiveOrdersAsync(Guid userId, CancellationToken ct) => Task.FromResult(0);
    public Task<bool> HasOrderedAsync(Guid userId, CancellationToken ct) => Task.FromResult(false);
}

public sealed class CustomersOptions
{
    public const string Section = "Customers";

    /// <summary>Base64 HMAC key for push-token lookup hashes. From env only.</summary>
    public string? PushTokenHashKey { get; set; }

    /// <summary>For example https://loghmechiapp.ir/i/{code}.</summary>
    public string InviteLinkTemplate { get; set; } = "https://loghmechiapp.ir/i/{code}";

    /// <summary>The share text; {code} and {link} are replaced. ASCII here; the real text comes from settings.</summary>
    public string InviteTextTemplate { get; set; } = "Join Loghme Chi with my code {code}: {link}";
}

public sealed class OptionsInviteTemplate(CustomersOptions options) : IInviteTemplate
{
    public string LinkFor(string code)
        => options.InviteLinkTemplate.Replace("{code}", Uri.EscapeDataString(code), StringComparison.Ordinal);

    public string TextFor(string code)
        => options.InviteTextTemplate.Replace("{code}", code, StringComparison.Ordinal)
            .Replace("{link}", LinkFor(code), StringComparison.Ordinal);
}

/// <summary>Runs <c>AnonymizeDeletedAccountsCommand</c> every hour (and once at start-up) until it returns 0.</summary>
public sealed partial class AccountAnonymizer(IServiceScopeFactory scopes, TimeProvider clock, ILogger<AccountAnonymizer>? logger = null) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <summary>One run: batches until none is left. Returns the total. Public for tests.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var total = 0;
        while (!ct.IsCancellationRequested)
        {
            await using var scope = scopes.CreateAsyncScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var result = await sender.Send(new AnonymizeDeletedAccountsCommand(), ct);
            if (result.IsFailure)
            {
                throw new InvalidOperationException("Account anonymization did not complete.");
            }

            if (result.Value == 0)
            {
                break;
            }

            total += result.Value;
        }

        return total;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, clock);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogAnonymizationFailed(logger ?? NullLogger<AccountAnonymizer>.Instance, error.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account anonymization failed ({ErrorType})")]
    private static partial void LogAnonymizationFailed(ILogger logger, string errorType);
}
