using System.Text.Encodings.Web;
using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Identity.Application.Admins;

public sealed record AdminAccount(Guid Id, string Name, string MobileMasked, string Email, string Role,
    AdminWebCity? City, bool Active, DateTimeOffset? LastLoginAt);
public sealed record AdminAccountList(IReadOnlyList<AdminAccount> Items);
public sealed record AdminAccountSnapshot(bool Active);
public sealed record AdminAccountCreatedAudit(string Reason, string Ip, string Role, Guid? CityId);
public sealed record AdminAccountStatusAudit(string Reason, string Ip, AdminAccountSnapshot Before, AdminAccountSnapshot After);

public interface IAdminAccountStore
{
    Task<IReadOnlyList<AdminAccount>> ListAsync(CancellationToken ct);
    Task LockStatusChangesAsync(CancellationToken ct);
    Task<Guid?> ResolveAdminIdAsync(Guid userId, CancellationToken ct);
    Task<AdminAccount?> ProjectAsync(AdminUser admin, CancellationToken ct);
    /// <summary>Whether a deployment assignment already uses this sign-in email.</summary>
    bool IsConfiguredEmail(string email);
    Task<AdminWebCity?> FindCityAsync(Guid cityId, CancellationToken ct);
    Task<bool> HasOtherActiveSuperAsync(Guid adminId, CancellationToken ct);
    Task RevokeAdminSessionsAsync(string canonicalPhone, DateTimeOffset at, CancellationToken ct);
}

public sealed record ListAdminAccountsQuery(Guid ActorUserId) : IQuery<Result<AdminAccountList>>, IAdminRequest
{
    public string Permission => AdminPermissions.AdminsManage;
}

/// <summary>Re-checks the super role before a stored response is replayed.</summary>
public sealed record AuthorizeAdminAccountChangeQuery(Guid ActorUserId) : IQuery<Result<string>>, IAdminRequest
{
    public string Permission => AdminPermissions.AdminsManage;
}

public sealed record SetAdminAccountStatusCommand(Guid ActorUserId, Guid AdminId, bool? Active, string Reason, string Password,
    string RemoteIp) : ICommand<Result<AdminAccount>>, IAdminRequest
{
    public string Permission => AdminPermissions.AdminsManage;

    public override string ToString() => $"SetAdminAccountStatusCommand {{ ActorUserId = {ActorUserId}, AdminId = {AdminId} }}";
}

public sealed class ListAdminAccountsQueryValidator : AbstractValidator<ListAdminAccountsQuery>
{
    public ListAdminAccountsQueryValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class AuthorizeAdminAccountChangeQueryValidator : AbstractValidator<AuthorizeAdminAccountChangeQuery>
{
    public AuthorizeAdminAccountChangeQueryValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class SetAdminAccountStatusCommandValidator : AbstractValidator<SetAdminAccountStatusCommand>
{
    public SetAdminAccountStatusCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.AdminId).NotEmpty();
        RuleFor(command => command.Active).NotNull();
        RuleFor(command => command.Reason).Length(10, 500);
        RuleFor(command => command.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class AdminAccountHandler(IAdminAccountStore store, IAdminCityScope scope, IAdminRiskConfirmation confirmation,
    IAdminUserRepository admins, IOtpChallengeRepository challenges, IOtpCodeGenerator codes, IOtpHasher hasher,
    IOtpCodeProtector protector, IAuditLog audit, TimeProvider clock)
    : IQueryHandler<ListAdminAccountsQuery, Result<AdminAccountList>>,
      IQueryHandler<AuthorizeAdminAccountChangeQuery, Result<string>>,
      ICommandHandler<CreateAdminCommand, Result<AdminAccount>>,
      ICommandHandler<SetAdminAccountStatusCommand, Result<AdminAccount>>
{
    private static readonly Error ForbiddenRole = new("FORBIDDEN_ROLE", "This operation is limited to global administrators.", ErrorKind.Forbidden);
    private static readonly Error SelfDisable = new("ADMIN_SELF_DISABLE", "You cannot disable your own admin account.", ErrorKind.Conflict);
    private static readonly Error LastActiveSuper = new("ADMIN_LAST_ACTIVE_SUPER", "At least one active super admin is required.", ErrorKind.Conflict);

    public async ValueTask<Result<AdminAccountList>> Handle(ListAdminAccountsQuery query, CancellationToken cancellationToken)
    {
        if (await scope.GetAsync(query.ActorUserId, cancellationToken) is not { CityId: null })
        {
            return ForbiddenRole;
        }

        return new AdminAccountList(await store.ListAsync(cancellationToken));
    }

    public async ValueTask<Result<string>> Handle(AuthorizeAdminAccountChangeQuery query, CancellationToken cancellationToken)
        => await scope.GetAsync(query.ActorUserId, cancellationToken) is { CityId: null }
            ? Result<string>.Success("admin-accounts:super")
            : ForbiddenRole;

    public async ValueTask<Result<AdminAccount>> Handle(CreateAdminCommand command, CancellationToken cancellationToken)
    {
        await store.LockStatusChangesAsync(cancellationToken);
        if (await scope.GetAsync(command.ActorUserId, cancellationToken) is not { CityId: null } ||
            await store.ResolveAdminIdAsync(command.ActorUserId, cancellationToken) is not { } actorId)
        {
            return ForbiddenRole;
        }

        var proof = await confirmation.VerifyAsync(command.ActorUserId, command.Password, cancellationToken);
        if (proof.IsFailure)
        {
            return proof.Error;
        }

        if (command.CityId is { } cityId && await store.FindCityAsync(cityId, cancellationToken) is null)
        {
            return CommonErrors.Validation(new Dictionary<string, string[]> { ["cityId"] = ["Choose a configured service city."] });
        }

        var phone = PhoneNumber.Create(command.Mobile);
        if (phone.IsFailure)
        {
            return phone.Error;
        }

        if (await admins.GetByPhoneAsync(phone.Value, cancellationToken) is not null || store.IsConfiguredEmail(command.Email) ||
            await admins.GetByEmailAsync(command.Email, cancellationToken) is not null)
        {
            return AdminErrors.AdminExists;
        }

        var now = clock.GetUtcNow();
        var created = AdminUser.CreateForPanel(phone.Value, command.Name, command.Email, command.Role, command.CityId, actorId, now);
        if (created.IsFailure)
        {
            return created.Error;
        }

        // The invitation is a sign-in code. The first sign-in with it answers the one-time password setup token.
        await challenges.LockPhoneForIssueAsync(phone.Value, cancellationToken);
        if (await challenges.CountIssuedSinceAsync(phone.Value, now - OtpPolicy.ThrottleWindow, cancellationToken) >= OtpPolicy.MaxPerPhone)
        {
            return CommonErrors.RateLimited;
        }

        AdminSignInCodes.Issue(challenges, codes, hasher, protector, phone.Value, null, null, now);
        var admin = created.Value;
        admins.Add(admin);
        var details = new AdminAccountCreatedAudit(command.Reason, AdminAuditPrivacy.MaskIp(command.RemoteIp), command.Role, command.CityId);
        audit.Record(AuditEntry.Record(actorId, AuditActions.AdminCreated, "admin", admin.Id.ToString(), AdminAuditJson.Write(details), now));
        return await store.ProjectAsync(admin, cancellationToken) is { } account ? account : CommonErrors.Conflict;
    }

    public async ValueTask<Result<AdminAccount>> Handle(SetAdminAccountStatusCommand command, CancellationToken cancellationToken)
    {
        await store.LockStatusChangesAsync(cancellationToken);
        if (await scope.GetAsync(command.ActorUserId, cancellationToken) is not { CityId: null } ||
            await store.ResolveAdminIdAsync(command.ActorUserId, cancellationToken) is not { } actorId)
        {
            return ForbiddenRole;
        }

        var proof = await confirmation.VerifyAsync(command.ActorUserId, command.Password, cancellationToken);
        if (proof.IsFailure)
        {
            return proof.Error;
        }

        var admin = await admins.GetByIdAsync(command.AdminId, cancellationToken);
        if (admin is null || await store.ProjectAsync(admin, cancellationToken) is not { } account)
        {
            return CommonErrors.NotFound;
        }

        var active = command.Active!.Value;
        if (active == account.Active)
        {
            return account;
        }

        if (!active && actorId == admin.Id)
        {
            return SelfDisable;
        }

        if (!active && account.Role == "super" && !await store.HasOtherActiveSuperAsync(admin.Id, cancellationToken))
        {
            return LastActiveSuper;
        }

        var now = clock.GetUtcNow();
        if (active)
        {
            admin.Activate();
        }
        else
        {
            admin.Deactivate();
            await store.RevokeAdminSessionsAsync(admin.Phone, now, cancellationToken);
        }

        var details = new AdminAccountStatusAudit(command.Reason.Trim(), AdminAuditPrivacy.MaskIp(command.RemoteIp),
            new AdminAccountSnapshot(account.Active), new AdminAccountSnapshot(active));
        audit.Record(AuditEntry.Record(actorId, AuditActions.AdminStatusChanged, "admin", admin.Id.ToString(),
            AdminAuditJson.Write(details), now));
        return account with { Active = active };
    }
}

internal static class AdminAuditJson
{
    // The audit column is bounded; escaping every Persian letter would triple a valid reason past that bound.
    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Write<T>(T details) => JsonSerializer.Serialize(details, Options);
}
