// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Domain.Devices;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.Modules.Customers.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Customers.Infrastructure;

public sealed class CustomerProfileRepository(CustomersDbContext db, IReferralCodeGenerator codes, TimeProvider clock) : ICustomerProfileRepository
{
    /// <summary>INSERT ... ON CONFLICT (id) DO NOTHING, then load; retries a new code on a referral-code collision.</summary>
    public Task<CustomerProfile> GetOrCreateAsync(Guid userId, CancellationToken ct) => throw new NotImplementedException();

    public Task<bool> ReferralCodeExistsAsync(string code, CancellationToken ct) => throw new NotImplementedException();

    public Task<IReadOnlyList<CustomerProfile>> DueForAnonymizationAsync(DateTimeOffset cutoff, int batchSize, CancellationToken ct)
        => throw new NotImplementedException();
}

public sealed class CustomerSettingsRepository(CustomersDbContext db) : ICustomerSettingsRepository
{
    public Task<CustomerSettings> GetOrCreateAsync(Guid userId, CancellationToken ct) => throw new NotImplementedException();
}

public sealed class PushDeviceRepository(CustomersDbContext db) : IPushDeviceRepository
{
    public Task<PushDevice?> FindByTokenHashAsync(string tokenHash, CancellationToken ct) => throw new NotImplementedException();
    public Task<IReadOnlyList<PushDevice>> ForUserAsync(Guid userId, CancellationToken ct) => throw new NotImplementedException();
    public void Add(PushDevice device) => throw new NotImplementedException();
    public void Remove(PushDevice device) => throw new NotImplementedException();
}

/// <summary>8 characters from <see cref="Alphabet"/> (no 0/O/1/I/L), from RandomNumberGenerator only.</summary>
public sealed class ReferralCodeGenerator : IReferralCodeGenerator
{
    public const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    public const int Length = 8;

    public string Next() => throw new NotImplementedException();
}

/// <summary>
/// HMAC-SHA256 (key "Customers:PushTokenHashKey", base64, at least 32 bytes) for lookup, and
/// Data Protection (purpose "Dokoon.Customers.PushToken.v1") for storage.
/// </summary>
public sealed class PushTokenProtector(IDataProtectionProvider protection, CustomersOptions options) : IPushTokenProtector
{
    public string Hash(string token) => throw new NotImplementedException();
    public string Protect(string token) => throw new NotImplementedException();
    public string Unprotect(string cipher) => throw new NotImplementedException();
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

    /// <summary>For example https://dokoonapp.ir/i/{code}.</summary>
    public string InviteLinkTemplate { get; set; } = "https://dokoonapp.ir/i/{code}";

    /// <summary>The share text; {code} and {link} are replaced. ASCII here; the real text comes from settings.</summary>
    public string InviteTextTemplate { get; set; } = "Join Dokoon with my code {code}: {link}";
}

public sealed class OptionsInviteTemplate(CustomersOptions options) : IInviteTemplate
{
    public string LinkFor(string code) => throw new NotImplementedException();
    public string TextFor(string code) => throw new NotImplementedException();
}

/// <summary>Runs <c>AnonymizeDeletedAccountsCommand</c> every hour (and once at start-up) until it returns 0.</summary>
public sealed class AccountAnonymizer(IServiceScopeFactory scopes, TimeProvider clock) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <summary>One run: batches until none is left. Returns the total. Public for tests.</summary>
    public Task<int> RunOnceAsync(CancellationToken ct) => throw new NotImplementedException();

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => throw new NotImplementedException();
}
