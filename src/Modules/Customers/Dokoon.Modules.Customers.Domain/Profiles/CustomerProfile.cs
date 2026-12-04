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

    public bool IsDeleted => DeletedAt is not null;

    public static CustomerProfile Create(Guid userId, string referralCode, DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>Trimmed; 1..60 characters; otherwise <see cref="CustomerErrors.NameInvalid"/>.</summary>
    public Result Rename(string name) => throw new NotImplementedException();

    /// <summary>The city must already be checked as active by the caller.</summary>
    public void MoveTo(Guid cityId) => throw new NotImplementedException();

    /// <summary>
    /// Once only, before the first order, never the customer's own code (compared case-insensitively).
    /// The caller checks that the code exists.
    /// </summary>
    public Result UseReferral(string code, bool hasOrdered) => throw new NotImplementedException();

    /// <summary>
    /// Idempotent. Raises Identity's <c>SubjectSuspended(reason: account-deleted)</c> once, so every session
    /// ends and the phone number is freed.
    /// </summary>
    public void Delete(DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>Only for a profile deleted at least <see cref="RetentionAfterDeletion"/> ago: clears the name and city. Idempotent.</summary>
    public bool TryAnonymize(DateTimeOffset now) => throw new NotImplementedException();
}

/// <summary>Notification switches (B-19). PUT replaces the whole object.</summary>
public sealed class CustomerSettings : Entity<Guid>
{
    private CustomerSettings() { }

    public bool NotifyOrders { get; private set; }
    public bool NotifyPromos { get; private set; }
    public bool NotifyNews { get; private set; }

    /// <summary>Orders on, promos on, news off.</summary>
    public static CustomerSettings Default(Guid userId) => throw new NotImplementedException();

    public void Replace(bool notifyOrders, bool notifyPromos, bool notifyNews) => throw new NotImplementedException();
}
