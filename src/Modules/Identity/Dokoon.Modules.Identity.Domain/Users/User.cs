using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Domain.Users;

public enum UserStatus { Active, Suspended }

/// <summary>One person, identified by a verified mobile number. The same number may use several audiences.</summary>
public sealed class User : AggregateRoot<Guid>
{
    private User() { }

    public string Phone { get; private set; } = string.Empty;
    public UserStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsActive => Status == UserStatus.Active;

    /// <summary>Minimal for now; the ban/suspend mechanism with instant session revocation is B-15.</summary>
    public void Suspend() => Status = UserStatus.Suspended;

    public static User Register(PhoneNumber phone, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(phone);
        return new User { Id = Ids.New(), Phone = phone.Value, Status = UserStatus.Active, CreatedAt = now };
    }
}
