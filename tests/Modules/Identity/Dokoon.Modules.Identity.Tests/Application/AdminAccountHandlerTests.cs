using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Dokoon.Modules.Identity.Tests.Application;

public sealed class AdminAccountHandlerTests
{
    private const string Mobile = "09125550000";
    private readonly Guid _actorUserId = Guid.NewGuid();
    private readonly Guid _actorAdminId = Guid.NewGuid();
    private readonly IAdminAccountStore _store = Substitute.For<IAdminAccountStore>();
    private readonly IAdminCityScope _scope = Substitute.For<IAdminCityScope>();
    private readonly IAdminRiskConfirmation _risk = Substitute.For<IAdminRiskConfirmation>();
    private readonly IAdminUserRepository _admins = Substitute.For<IAdminUserRepository>();
    private readonly IOtpChallengeRepository _challenges = Substitute.For<IOtpChallengeRepository>();
    private readonly IOtpCodeGenerator _codes = Substitute.For<IOtpCodeGenerator>();
    private readonly IOtpHasher _hasher = Substitute.For<IOtpHasher>();
    private readonly IOtpCodeProtector _protector = Substitute.For<IOtpCodeProtector>();
    private readonly IAuditLog _audit = Substitute.For<IAuditLog>();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero));

    public AdminAccountHandlerTests()
    {
        _scope.GetAsync(_actorUserId, Arg.Any<CancellationToken>()).Returns(new AdminCityScope(null));
        _store.ResolveAdminIdAsync(_actorUserId, Arg.Any<CancellationToken>()).Returns(_actorAdminId);
        _risk.VerifyAsync(_actorUserId, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        _codes.Next().Returns("4821");
        _hasher.Hash("4821").Returns("hashed");
        _protector.Protect("4821").Returns("protected");
        _store.ProjectAsync(Arg.Any<AdminUser>(), Arg.Any<CancellationToken>()).Returns(call => Project(call.Arg<AdminUser>()));
    }

    private static AdminAccount Project(AdminUser admin)
        => new(admin.Id, admin.DisplayName ?? "x", "0912***0000", admin.Email ?? "x", admin.PanelRole ?? "super", null, admin.IsActive, null);

    private AdminAccountHandler Handler()
        => new(_store, _scope, _risk, _admins, _challenges, _codes, _hasher, _protector, _audit, _clock);

    private CreateAdminCommand Create(string role = "super", Guid? cityId = null)
        => new(_actorUserId, "Operator", Mobile, "Operator@Example.Test", role, cityId, "A long enough reason", "secret", "203.0.113.9");

    [Fact]
    public async Task Creating_an_admin_writes_an_audit_entry_and_queues_the_invitation_code()
    {
        var result = await Handler().Handle(Create(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        _admins.Received(1).Add(Arg.Is<AdminUser>(a => a.NeedsPassword && a.CreatedBy == _actorAdminId
            && a.Email == "operator@example.test" && a.Permissions.Count == AdminPermissions.All.Count));
        _challenges.Received(1).Add(Arg.Is<OtpChallenge>(c => c.DomainEvents.OfType<OtpSmsRequested>().Single().ProtectedCode == "protected"));
        _audit.Received(1).Record(Arg.Is<AuditEntry>(e => e.Action == AuditActions.AdminCreated && e.ActorId == _actorAdminId
            && e.TargetId == result.Value.Id.ToString() && !e.Details!.Contains(Mobile) && !e.Details.Contains("203.0.113.9")));
    }

    [Fact]
    public async Task Creating_an_admin_twice_is_a_conflict_by_phone_stored_email_or_configured_email()
    {
        var existing = AdminUser.Create(PhoneNumber.Create(Mobile).Value, [], null, _clock.GetUtcNow()).Value;
        _admins.GetByPhoneAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>()).Returns(existing, (AdminUser?)null, null);
        _store.IsConfiguredEmail(Arg.Any<string>()).Returns(true, false);
        _admins.GetByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(existing);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            (await Handler().Handle(Create(), CancellationToken.None)).Error.ShouldBe(AdminErrors.AdminExists);
        }

        _admins.DidNotReceiveWithAnyArgs().Add(default!);
        _challenges.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task A_city_scoped_actor_cannot_create_or_change_accounts()
    {
        _scope.GetAsync(_actorUserId, Arg.Any<CancellationToken>()).Returns(new AdminCityScope(Guid.NewGuid()));

        (await Handler().Handle(Create(), CancellationToken.None)).Error.Code.ShouldBe("FORBIDDEN_ROLE");
        (await Handler().Handle(new SetAdminAccountStatusCommand(_actorUserId, Guid.NewGuid(), false, "A long enough reason", "x", ""),
            CancellationToken.None)).Error.Code.ShouldBe("FORBIDDEN_ROLE");
        await _risk.DidNotReceiveWithAnyArgs().VerifyAsync(default, default!, default);
    }

    [Fact]
    public async Task The_last_active_super_admin_stays_enabled()
    {
        var target = AdminUser.CreateForPanel(PhoneNumber.Create(Mobile).Value, "Other", "o@example.test", "super", null, _actorAdminId, _clock.GetUtcNow()).Value;
        _admins.GetByIdAsync(target.Id, Arg.Any<CancellationToken>()).Returns(target);
        _store.HasOtherActiveSuperAsync(target.Id, Arg.Any<CancellationToken>()).Returns(false);

        var result = await Handler().Handle(new SetAdminAccountStatusCommand(_actorUserId, target.Id, false, "A long enough reason", "x", ""), CancellationToken.None);

        result.Error.Code.ShouldBe("ADMIN_LAST_ACTIVE_SUPER");
        target.IsActive.ShouldBeTrue();
        await _store.DidNotReceiveWithAnyArgs().RevokeAdminSessionsAsync(default!, default, default);
    }

    [Theory]
    [InlineData("super", true)]
    [InlineData("city", false)]
    [InlineData("owner", false)]
    public void A_panel_account_needs_a_matching_role_and_city(string role, bool withCity)
        => AdminUser.CreateForPanel(PhoneNumber.Create(Mobile).Value, "Other", "o@example.test", role, withCity ? Guid.NewGuid() : null,
            _actorAdminId, _clock.GetUtcNow()).Error.ShouldBe(AdminErrors.PanelRoleInvalid);
}
