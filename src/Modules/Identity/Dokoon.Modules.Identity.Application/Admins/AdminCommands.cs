using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Identity.Application.Admins;

/// <summary>
/// POST /admin/auth/otp/request. A number that is not an active admin gets the same answer as an admin, and
/// no SMS (no enumeration).
/// </summary>
public sealed record RequestAdminOtpCommand(string Phone, string? ClientIp, string? DeviceId) : ICommand<Result<OtpRequested>>;

/// <summary>
/// POST /admin/auth/verify: SMS code and password in one request. An admin without a password gets a
/// setup token instead of a session (Password is then ignored).
/// </summary>
public sealed record AdminSignInCommand(string Phone, string Code, string? Password, string? DeviceId) : ICommand<Result<AdminSignInResult>>
{
    public override string ToString() => "AdminSignInCommand { }";
}

/// <param name="Tokens">The admin session (12 hours), or null when <paramref name="SetupToken"/> is set.</param>
/// <param name="SetupToken">One-time token for setting the first password; null once a password exists.</param>
/// <param name="Permissions">What the admin may do, for the panel menu.</param>
/// <param name="BrowserProfile">Assigned panel profile, only when starting a cookie session.</param>
public sealed record AdminSignInResult(SessionTokens? Tokens, string? SetupToken, IReadOnlyCollection<string> Permissions,
    AdminWebProfile? BrowserProfile = null)
{
    public override string ToString() => nameof(AdminSignInResult);
}

/// <summary>POST /admin/auth/password: redeem the setup token, set the first password and start the session.</summary>
public sealed record SetAdminPasswordCommand(string SetupToken, string NewPassword, string? DeviceId) : ICommand<Result<AdminSignInResult>>
{
    // The browser marker is chosen by the server, not taken from a supplied device id.
    public static SetAdminPasswordCommand ForClient(string setupToken, string newPassword, string? deviceId, bool browser)
        => new(setupToken, newPassword, browser ? SessionPolicy.AdminBrowserDeviceId
            : deviceId == SessionPolicy.AdminBrowserDeviceId ? null : deviceId);

    public override string ToString() => "SetAdminPasswordCommand { }";
}

/// <summary>
/// POST /admin/auth/password/change: a fresh SMS code and the current password. Every other session of the
/// admin is revoked.
/// </summary>
public sealed record ChangeAdminPasswordCommand(Guid ActorUserId, Guid SessionId, string Code, string CurrentPassword, string NewPassword)
    : ICommand<Result>, IAdminRequest
{
    /// <summary>Any signed-in admin may change their own password.</summary>
    public string? Permission => null;

    public override string ToString() => $"ChangeAdminPasswordCommand {{ ActorUserId = {ActorUserId} }}";
}

/// <summary>POST /admin/admins: a super admin adds a panel account; the new admin sets their own password after the SMS code.</summary>
public sealed record CreateAdminCommand(Guid ActorUserId, string Name, string Mobile, string Email, string Role, Guid? CityId,
    string Reason, string Password, string RemoteIp) : ICommand<Result<AdminAccount>>, IAdminRequest
{
    public string? Permission => AdminPermissions.AdminsManage;

    public override string ToString() => $"CreateAdminCommand {{ ActorUserId = {ActorUserId}, Role = {Role} }}";
}
