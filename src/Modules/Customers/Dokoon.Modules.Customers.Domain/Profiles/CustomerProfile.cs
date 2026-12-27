using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Customers.Domain.Profiles;

/// <summary>
/// The customer side of an Identity user (B-19). <see cref="Entity{TId}.Id"/> is the Identity user id.
/// Created on first use; deleted accounts keep the row (soft delete) until anonymized after 30 days.
/// </summary>
public sealed class CustomerProfile : AggregateRoot<Guid>
{
    public const int NameMaxLength = 60;

    /// <summary>How long a deleted account keeps its data before anonymization (owner decision 1).</summary>
    public static readonly TimeSpan RetentionAfterDeletion = TimeSpan.FromDays(30);

    private CustomerProfile() { }

    public string? Name { get; private set; }
    public Guid? CityId { get; private set; }

    /// <summary>This customer's own code to share. Unique, unguessable (see <c>IReferralCodeGenerator</c>).</summary>
    public string ReferralCode { get; private set; } = string.Empty;

    /// <summary>The code of the customer who referred this one. Set at most once.</summary>
    public string? ReferredBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }
    public DateTimeOffset? AnonymizedAt { get; private set; }
    public bool OrderBlocked { get; private set; }
    public DateTimeOffset? OrderBlockedUntil { get; private set; }

    public bool IsDeleted => DeletedAt is not null;

    public static CustomerProfile Create(Guid userId, string referralCode, DateTimeOffset now)
        => new() { Id = userId, ReferralCode = referralCode.ToUpperInvariant(), CreatedAt = now };

    /// <summary>Trimmed; 1..60 characters; otherwise <see cref="CustomerErrors.NameInvalid"/>.</summary>
    public Result Rename(string name)
    {
        var trimmed = name?.Trim();
        if (trimmed is null || trimmed.Length is < 1 or > NameMaxLength)
        {
            return CustomerErrors.NameInvalid;
        }

        Name = trimmed;
        return Result.Success();
    }

    /// <summary>Replaces the order restriction. A block without an expiration requires an explicit unblock.</summary>
    public Result ChangeOrderBlock(bool blocked, DateTimeOffset? until, DateTimeOffset now)
    {
        if (until is not null && (!blocked || until <= now))
        {
            return CustomerErrors.InvalidOrderBlockExpiration;
        }

        OrderBlocked = blocked;
        OrderBlockedUntil = until;
        return Result.Success();
    }

    public bool CanPlaceOrder(DateTimeOffset now)
        => !IsDeleted && (!OrderBlocked || OrderBlockedUntil <= now);

    /// <summary>The city must already be checked as active by the caller.</summary>
    public void MoveTo(Guid cityId) => CityId = cityId;

    /// <summary>
    /// Once only, before the first order, never the customer's own code (compared case-insensitively).
    /// The caller checks that the code exists.
    /// </summary>
    public Result UseReferral(string code, bool hasOrdered)
    {
        if (hasOrdered || ReferredBy is not null)
        {
            return CustomerErrors.ReferralLocked;
        }

        if (string.IsNullOrWhiteSpace(code) || string.Equals(code, ReferralCode, StringComparison.OrdinalIgnoreCase))
        {
            return CustomerErrors.ReferralInvalid;
        }

        ReferredBy = code.ToUpperInvariant();
        return Result.Success();
    }

    /// <summary>
    /// Idempotent. Raises Identity's <c>SubjectSuspended(reason: account-deleted)</c> once, so every session
    /// ends and the phone number is freed.
    /// </summary>
    public void Delete(DateTimeOffset now)
    {
        if (DeletedAt is not null)
        {
            return;
        }

        DeletedAt = now;
        Raise(new SubjectSuspended(Ids.New(), now, Id, SuspensionReasons.AccountDeleted));
    }

    /// <summary>Only for a profile deleted at least <see cref="RetentionAfterDeletion"/> ago: clears the name and city. Idempotent.</summary>
    public bool TryAnonymize(DateTimeOffset now)
    {
        if (DeletedAt is not { } deleted || now - deleted < RetentionAfterDeletion || AnonymizedAt is not null)
        {
            return false;
        }

        Name = null;
        CityId = null;
        ReferredBy = null;
        AnonymizedAt = now;
        return true;
    }
}

/// <summary>Notification switches (B-19). PUT replaces the whole object.</summary>
public sealed class CustomerSettings : Entity<Guid>
{
    private CustomerSettings() { }

    public bool NotifyOrders { get; private set; }
    public bool NotifyPromos { get; private set; }
    public bool NotifyNews { get; private set; }

    /// <summary>Orders on, promos on, news off.</summary>
    public static CustomerSettings Default(Guid userId)
        => new() { Id = userId, NotifyOrders = true, NotifyPromos = true };

    public void Replace(bool notifyOrders, bool notifyPromos, bool notifyNews)
    {
        NotifyOrders = notifyOrders;
        NotifyPromos = notifyPromos;
        NotifyNews = notifyNews;
    }
}
