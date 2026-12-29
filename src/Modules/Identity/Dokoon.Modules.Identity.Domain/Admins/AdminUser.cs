using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Domain.Admins;

/// <summary>Stable permission names. An admin endpoint and its command both name exactly one (deny by default).</summary>
public static class AdminPermissions
{
    public const string AdminsManage = "admins.manage";
    public const string UsersView = "users.view";
    public const string UsersBan = "users.ban";
    public const string ContentManage = "content.manage";
    public const string ZonesManage = "zones.manage";
    public const string PartnersReview = "partners.review";
    public const string ReviewsManage = "reviews.manage";
    public const string CampaignsManage = "campaigns.manage";
    public const string PaymentsManage = "payments.manage";
    public const string SupportManage = "support.manage";
    public const string AuditView = "audit.view";
    public const string OrdersView = "orders.view";
    public const string OrdersManage = "orders.manage";

    public static readonly IReadOnlyList<string> All =
        [AdminsManage, UsersView, UsersBan, ContentManage, ReviewsManage, CampaignsManage, ZonesManage, PartnersReview, SupportManage,
            AuditView, "catalog.photos.review", PaymentsManage, "fleets.manage", OrdersView, OrdersManage,
            "orders.reports.manage", "notifications.broadcast"];

    public static readonly IReadOnlyList<string> CityScoped =
        [UsersView, UsersBan, ContentManage, ReviewsManage, CampaignsManage, PartnersReview, SupportManage,
            "catalog.photos.review", PaymentsManage, OrdersView, OrdersManage, "orders.reports.manage"];
}

/// <summary>Panel roles of the admin contract and the permissions a new account of each role starts with.</summary>
public static class AdminRoles
{
    public const string Super = "super";
    public const string City = "city";

    /// <summary>
    /// A city admin holds the permissions of the city-scoped operations only; each handler still checks the city.
    /// Account, audit, zone, fleet and broadcast management stay with super admins.
    /// </summary>
    public static IReadOnlyList<string> PermissionsOf(string role) => role switch
    {
        Super => AdminPermissions.All,
        City => AdminPermissions.CityScoped,
        _ => [],
    };
}

/// <summary>Owner decision 6: SMS code plus password on every sign-in; no TOTP.</summary>
public static class AdminPasswordPolicy
{
    public const int MinLength = 12;
    public const int MaxLength = 128;
    public const int MaxFailures = 5;
    public static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    /// <summary>One-time token after the first SMS code of a new admin; only sets the password.</summary>
    public static readonly TimeSpan SetupTokenLifetime = TimeSpan.FromMinutes(10);

    /// <summary>Revoke reason of the other sessions after a password change.</summary>
    public const string PasswordChangedReason = "password-changed";
}

public static class AdminErrors
{
    /// <summary>Wrong code, wrong password, unknown admin and a locked account all answer this, the same way.</summary>
    public static readonly Error SignInFailed = new("UNAUTHORIZED", "Sign in to continue.", ErrorKind.Unauthorized);

    public static readonly Error PasswordWeak = new("PASSWORD_WEAK", "The password must be 12 to 128 characters.", ErrorKind.Validation);

    public static readonly Error SetupTokenInvalid = new("UNAUTHORIZED", "Sign in to continue.", ErrorKind.Unauthorized);

    public static readonly Error AdminExists = new("ADMIN_EXISTS", "This phone is already an admin.", ErrorKind.Conflict);

    public static readonly Error PanelRoleInvalid = new("ADMIN_ROLE_INVALID", "A city admin needs a city and a super admin has none.", ErrorKind.Validation);

    public static readonly Error PermissionUnknown = new("PERMISSION_UNKNOWN", "Unknown permission.", ErrorKind.Validation);
}

/// <summary>
/// A person allowed into the admin panel (B-14). Signs in with an SMS code (Identity OTP, audience admin) and a
/// password. A new admin has no password until the first sign-in sets it. Failure counting and the lock live
/// in their own table (see <c>IAdminLockout</c>) so a rolled-back command still counts.
/// </summary>
public sealed class AdminUser : AggregateRoot<Guid>
{
    private readonly List<string> _permissions = [];

    private AdminUser() { }

    public string Phone { get; private set; } = string.Empty;

    /// <summary>Versioned PBKDF2 hash; null until the admin sets a password.</summary>
    public string? PasswordHash { get; private set; }

    public DateTimeOffset? PasswordChangedAt { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public IReadOnlyCollection<string> Permissions => _permissions.AsReadOnly();

    /// <summary>Panel assignment of an account created in the panel; all null when only the deployment settings assign it.</summary>
    public string? PanelRole { get; private set; }

    public Guid? PanelCityId { get; private set; }
    public string? DisplayName { get; private set; }

    /// <summary>Sign-in email, stored in lower case.</summary>
    public string? Email { get; private set; }

    public bool NeedsPassword => PasswordHash is null;

    /// <summary>Unknown permission names fail with <see cref="AdminErrors.PermissionUnknown"/>; duplicates collapse.</summary>
    public static Result<AdminUser> Create(PhoneNumber phone, IEnumerable<string> permissions, Guid? createdBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(phone);
        ArgumentNullException.ThrowIfNull(permissions);
        var requested = permissions.Distinct(StringComparer.Ordinal).ToArray();
        if (requested.Any(permission => !AdminPermissions.All.Contains(permission)))
        {
            return AdminErrors.PermissionUnknown;
        }

        var admin = new AdminUser { Id = Ids.New(), Phone = phone.Value, IsActive = true, CreatedBy = createdBy, CreatedAt = now };
        admin._permissions.AddRange(requested);
        return admin;
    }

    /// <summary>An account created in the panel: the role decides the permissions, and a city role is bound to one city.</summary>
    public static Result<AdminUser> CreateForPanel(PhoneNumber phone, string name, string email, string role, Guid? cityId,
        Guid createdBy, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        var paired = role == AdminRoles.Super ? cityId is null : role == AdminRoles.City && cityId is { } city && city != Guid.Empty;
        if (!paired)
        {
            return AdminErrors.PanelRoleInvalid;
        }

        var created = Create(phone, AdminRoles.PermissionsOf(role), createdBy, now);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var admin = created.Value;
        admin.PanelRole = role;
        admin.PanelCityId = cityId;
        admin.DisplayName = name.Trim();
        admin.Email = email.Trim().ToLowerInvariant();
        return admin;
    }

    /// <summary>
    /// Gives the first admin, created from the deployment settings, the super role of the panel. An admin that
    /// already has a role, or that does not hold every permission, is left alone.
    /// </summary>
    public bool AssignBootstrapSuper(string? name, string? email)
    {
        if (PanelRole is not null || CreatedBy is not null || AdminPermissions.All.Any(permission => !Has(permission)))
        {
            return false;
        }

        PanelRole = AdminRoles.Super;
        DisplayName = string.IsNullOrWhiteSpace(name) ? "Super admin" : name.Trim();
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
        return true;
    }

    /// <summary>The hash comes from the password hasher; the plain password never reaches the domain.</summary>
    public void SetPasswordHash(string passwordHash, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
        PasswordChangedAt = now;
    }

    public bool Has(string permission) => IsActive && _permissions.Contains(permission);

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;
}

/// <summary>Append-only record of an admin action. Never holds a phone, a token or an address in <see cref="Details"/>.</summary>
public sealed class AuditEntry : Entity<Guid>
{
    private AuditEntry() { }

    public Guid? ActorId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string? TargetType { get; private set; }
    public string? TargetId { get; private set; }
    public string? Details { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    public static AuditEntry Record(Guid? actorId, string action, string? targetType, string? targetId, string? details, DateTimeOffset now)
        => new()
        {
            Id = Ids.New(),
            ActorId = actorId,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            Details = details,
            OccurredAt = now,
        };
}

public static class AuditActions
{
    public const string AdminBootstrapped = "admin.bootstrapped";
    public const string AdminCreated = "admin.created";
    public const string AdminSignedIn = "admin.signed-in";
    public const string AdminSignInFailed = "admin.sign-in-failed";
    public const string AdminPasswordSet = "admin.password-set";
    public const string AdminPasswordChanged = "admin.password-changed";
    public const string AdminStatusChanged = "admin.status.changed";
}
