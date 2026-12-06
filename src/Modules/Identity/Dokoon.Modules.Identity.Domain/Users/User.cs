using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Domain.Users;

/// <summary>Deleted is final: the row stays for audit, the phone number is free for a brand-new user.</summary>
public enum UserStatus { Active, Suspended, Deleted }

/// <summary>One person, identified by a verified mobile number. The same number may use several audiences.</summary>
public sealed class User : AggregateRoot<Guid>
{
    private User() { }

    public string Phone { get; private set; } = string.Empty;
    public UserStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Set once, when the account is deleted (B-19). Null for every other status.</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    public bool IsActive => Status == UserStatus.Active;

    /// <summary>A ban (B-15). Sessions are revoked by the caller; a deleted user stays deleted.</summary>
    public void Suspend()
    {
        if (Status == UserStatus.Deleted)
        {
            return;
        }

        Status = UserStatus.Suspended;
    }

    /// <summary>Lifts a ban. No effect on an active or a deleted user.</summary>
    public void Reinstate()
    {
        if (Status == UserStatus.Suspended)
        {
            Status = UserStatus.Active;
        }
    }

    /// <summary>
    /// The customer deleted the account. Idempotent: a second call keeps the first <see cref="DeletedAt"/>.
    /// The phone stays on the row for audit; lookups by phone skip deleted users.
    /// </summary>
    public void Delete(DateTimeOffset now)
    {
        Status = UserStatus.Deleted;
        DeletedAt ??= now;
    }

    public static User Register(PhoneNumber phone, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(phone);
        return new User { Id = Ids.New(), Phone = phone.Value, Status = UserStatus.Active, CreatedAt = now };
    }
}
