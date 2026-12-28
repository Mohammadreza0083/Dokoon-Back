using System.Net.Mail;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Infrastructure.Admins;

public sealed class AdminPanelOptions
{
    public const string Section = "AdminPanel";
    public Dictionary<string, AdminPanelAssignment> Assignments { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The deployment assignment wins; otherwise the one stored when the account was created in the panel.</summary>
    public AdminPanelAssignment? AssignmentOf(AdminUser admin)
    {
        ArgumentNullException.ThrowIfNull(admin);
        if (Assignments.TryGetValue(admin.Id.ToString(), out var configured))
        {
            return configured;
        }

        return admin.PanelRole is { } role
            ? new AdminPanelAssignment
            {
                Role = role,
                CityId = admin.PanelCityId,
                Name = admin.DisplayName ?? string.Empty,
                Email = admin.Email ?? string.Empty,
            }
            : null;
    }
}

public sealed class AdminPanelAssignment
{
    public string Role { get; init; } = string.Empty;
    public Guid? CityId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
}

public sealed class AdminPanelOptionsValidator : IValidateOptions<AdminPanelOptions>
{
    public ValidateOptionsResult Validate(string? name, AdminPanelOptions options)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, assignment) in options.Assignments)
        {
            if (!Guid.TryParseExact(id, "D", out var adminId) || adminId == Guid.Empty ||
                !ValidScope(assignment) || assignment.Name.Trim().Length is < 1 or > 120 ||
                assignment.Email.Length > 254 || !MailAddress.TryCreate(assignment.Email, out var address) ||
                !string.Equals(address.Address, assignment.Email, StringComparison.OrdinalIgnoreCase) || !seen.Add(assignment.Email))
            {
                return ValidateOptionsResult.Fail("Admin panel assignments need unique emails, valid admin IDs, names and an explicit role/city.");
            }
        }

        return ValidateOptionsResult.Success;
    }

    private static bool ValidScope(AdminPanelAssignment assignment)
        => assignment.Role == "super" && assignment.CityId is null ||
            assignment.Role == "city" && assignment.CityId is { } city && city != Guid.Empty;
}

public sealed class AdminPanelAccess(IOptions<AdminPanelOptions> settings, IAdminUserRepository admins, IUserRepository users,
    AdminPasswordCheck passwords, IAdminLockout lockout, TimeProvider clock, IPublicCityNames? cities = null)
    : IAdminWebProfiles, IAdminCityScope, IAdminRiskConfirmation
{
    public Task<AdminUser?> FindByEmailAsync(string email, CancellationToken ct)
    {
        foreach (var (id, assignment) in settings.Value.Assignments)
        {
            if (string.Equals(email, assignment.Email, StringComparison.OrdinalIgnoreCase) && Guid.TryParse(id, out var adminId))
            {
                return admins.GetByIdAsync(adminId, ct);
            }
        }

        return admins.GetByEmailAsync(email, ct);
    }

    public async Task<AdminWebProfile?> GetAsync(AdminUser admin, CancellationToken ct)
    {
        if (!admin.IsActive || settings.Value.AssignmentOf(admin) is not { } assignment)
        {
            return null;
        }

        if (assignment.Role == "super" && assignment.CityId is null)
        {
            return new AdminWebProfile(admin.Id, assignment.Name, assignment.Email, "super", null);
        }

        if (assignment.Role != "city" || assignment.CityId is not { } cityId || cityId == Guid.Empty ||
            cities is null || await cities.GetNameAsync(cityId, ct) is not { } name)
        {
            return null;
        }

        return new AdminWebProfile(admin.Id, assignment.Name, assignment.Email, "city", new AdminWebCity(cityId, name, true));
    }

    public async Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
    {
        var admin = await FindAsync(actorUserId, ct);
        if (admin is null || await GetAsync(admin, ct) is not { } profile)
        {
            return null;
        }

        return new AdminCityScope(profile.City?.Id);
    }

    public async Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
    {
        var admin = await FindAsync(actorUserId, ct);
        if (admin is not { IsActive: true, PasswordHash: { } hash } || await GetAsync(admin, ct) is null)
        {
            return CommonErrors.Forbidden;
        }

        var now = clock.GetUtcNow();
        if (await lockout.GetLockedUntilAsync(admin.Id, now, ct) is { } lockedUntil)
        {
            return AdminActionErrors.Locked(lockedUntil, now);
        }

        if (passwords.Matches(password, hash))
        {
            return Result.Success();
        }

        await lockout.RecordFailureAsync(admin.Id, now, ct);
        return await lockout.GetLockedUntilAsync(admin.Id, now, ct) is { } nextLock
            ? AdminActionErrors.Locked(nextLock, now)
            : AdminActionErrors.InvalidPassword;
    }

    private async Task<AdminUser?> FindAsync(Guid actorUserId, CancellationToken ct)
    {
        var user = await users.GetByIdAsync(actorUserId, ct);
        return user is { IsActive: true } && PhoneNumber.Create(user.Phone) is { IsSuccess: true } phone
            ? await admins.GetByPhoneAsync(phone.Value, ct)
            : null;
    }
}
