using Dokoon.Modules.Customers.Domain.Devices;
using Dokoon.Modules.Customers.Domain.Profiles;

namespace Dokoon.Modules.Customers.Application.Abstractions;

public interface ICustomerProfileRepository
{
    /// <summary>
    /// The profile of the user, created on first use (idempotent under parallel calls: one row per user,
    /// a unique referral code, a fresh code on collision). Also returns a deleted profile as it is.
    /// </summary>
    Task<CustomerProfile> GetOrCreateAsync(Guid userId, CancellationToken ct);

    /// <summary>True when some live profile owns <paramref name="code"/> (case-insensitive).</summary>
    Task<bool> ReferralCodeExistsAsync(string code, CancellationToken ct);

    /// <summary>Deleted at or before <paramref name="cutoff"/> and not anonymized yet, oldest first.</summary>
    Task<IReadOnlyList<CustomerProfile>> DueForAnonymizationAsync(DateTimeOffset cutoff, int batchSize, CancellationToken ct);
}

public interface ICustomerSettingsRepository
{
    /// <summary>The settings of the user, created with the defaults on first use.</summary>
    Task<CustomerSettings> GetOrCreateAsync(Guid userId, CancellationToken ct);
}

public interface IPushDeviceRepository
{
    Task LockRegistrationAsync(Guid userId, string tokenHash, CancellationToken ct);
    Task<PushDevice?> FindByTokenHashAsync(string tokenHash, CancellationToken ct);
    Task<IReadOnlyList<PushDevice>> ForUserAsync(Guid userId, CancellationToken ct);
    void Add(PushDevice device);
    void Remove(PushDevice device);
}

/// <summary>Referral codes: 8 characters of an unambiguous upper-case alphabet, from <c>RandomNumberGenerator</c> only.</summary>
public interface IReferralCodeGenerator
{
    string Next();
}

/// <summary>Push tokens are secrets: a keyed hash for lookup and Data Protection for storage.</summary>
public interface IPushTokenProtector
{
    string Hash(string token);
    string Protect(string token);
    string Unprotect(string cipher);
}

/// <summary>Counters owned by later modules (notifications E9, orders E6). Zero until they exist.</summary>
public interface ICustomerActivity
{
    Task<int> UnreadNotificationsAsync(Guid userId, CancellationToken ct);
    Task<int> ActiveOrdersAsync(Guid userId, CancellationToken ct);
    Task<bool> HasOrderedAsync(Guid userId, CancellationToken ct);
}

/// <summary>The invite link and share text for a code, from settings ("Customers:Invite").</summary>
public interface IInviteTemplate
{
    string LinkFor(string code);
    string TextFor(string code);
}

public interface IAddressRepository
{
    /// <summary>Serializes address writes of one customer (transaction-scoped lock) until commit.</summary>
    Task LockOwnerAsync(Guid userId, CancellationToken ct);

    Task<int> CountLiveAsync(Guid userId, CancellationToken ct);

    /// <summary>Deletes live and soft-deleted address records after account retention expires.</summary>
    Task PurgeAsync(Guid userId, CancellationToken ct);

    /// <summary>Applies the specification (criteria, ordering, take) on the database.</summary>
    Task<IReadOnlyList<Dokoon.Modules.Customers.Domain.Addresses.Address>> ListAsync(
        Dokoon.BuildingBlocks.Application.Specifications.Specification<Dokoon.Modules.Customers.Domain.Addresses.Address> specification, CancellationToken ct);

    void Add(Dokoon.Modules.Customers.Domain.Addresses.Address address);
}
