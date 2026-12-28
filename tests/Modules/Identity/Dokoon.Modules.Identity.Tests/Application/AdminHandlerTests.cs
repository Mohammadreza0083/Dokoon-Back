using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Identity.Tests.Application;

/// <summary>E3 T4 (B-14): admin sign-in, first password, password change and new admins.</summary>
public sealed class AdminHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private const string RawPhone = "09121110000";
    private static readonly PhoneNumber Phone = PhoneNumber.Create(RawPhone).Value;
    private const string Password = "correct-horse-battery"; // synthetic test value

    private readonly IOtpChallengeRepository _challenges = Substitute.For<IOtpChallengeRepository>();
    private readonly IOtpAttemptGate _gate = Substitute.For<IOtpAttemptGate>();
    private readonly IOtpHasher _otpHasher = Substitute.For<IOtpHasher>();
    private readonly IOtpCodeGenerator _generator = Substitute.For<IOtpCodeGenerator>();
    private readonly IOtpCodeProtector _protector = Substitute.For<IOtpCodeProtector>();
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly ISessionRepository _sessions = Substitute.For<ISessionRepository>();
    private readonly ITokenService _tokens = Substitute.For<ITokenService>();
    private readonly IAdminUserRepository _admins = Substitute.For<IAdminUserRepository>();
    private readonly IPasswordHasher _passwords = Substitute.For<IPasswordHasher>();
    private readonly IAdminLockout _lockout = Substitute.For<IAdminLockout>();
    private readonly IAdminSetupTokens _setup = Substitute.For<IAdminSetupTokens>();
    private readonly ISessionRevoker _revoker = Substitute.For<ISessionRevoker>();
    private readonly IAuditLog _audit = Substitute.For<IAuditLog>();
    private readonly IAdminWebProfiles _profiles = Substitute.For<IAdminWebProfiles>();
    private readonly FakeTimeProvider _clock = new(Now.AddSeconds(20));
    private readonly OtpChallenge _challenge = OtpChallenge.Issue(Phone, "hashed-4821", null, null, Now);
    private readonly AdminUser _admin = AdminUser.Create(Phone, [AdminPermissions.UsersView], null, Now).Value;

    public AdminHandlerTests()
    {
        _challenges.GetLatestActiveAsync(Arg.Any<PhoneNumber>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(_challenge);
        _gate.TryReserveAttemptAsync(_challenge.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        _otpHasher.Verify("4821", "hashed-4821").Returns(true);
        _tokens.NewToken().Returns("plain-access", "plain-refresh");
        _tokens.Hash(Arg.Any<string>()).Returns(call => "h:" + call.Arg<string>());
        _admin.SetPasswordHash("stored-hash", Now);
        _profiles.GetAsync(_admin, Arg.Any<CancellationToken>()).Returns(new AdminWebProfile(_admin.Id, "Admin", "admin@example.invalid", "super", null));
        _admins.GetByPhoneAsync(Arg.Is<PhoneNumber>(p => p.Value == RawPhone), Arg.Any<CancellationToken>()).Returns(_admin);
        _admins.GetByIdAsync(_admin.Id, Arg.Any<CancellationToken>()).Returns(_admin);
        _passwords.Verify(Password, "stored-hash").Returns(true);
        _passwords.Hash(Arg.Any<string>()).Returns(call => "hashed:" + call.Arg<string>().Length);
        _setup.IssueAsync(Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns("setup-token");
    }

    [Fact]
    public async Task Browser_login_rejects_the_wrong_password_without_sending_a_code()
    {
        var handler = new BeginAdminWebLoginHandler(_admins, new AdminPasswordCheck(_passwords), _lockout,
            _challenges, _generator, _otpHasher, _protector, _clock, _profiles);
        var ct = TestContext.Current.CancellationToken;

        var result = await handler.Handle(new BeginAdminWebLoginCommand(RawPhone, "incorrect", null), ct);

        result.Error.Code.ShouldBe("INVALID_CREDENTIALS");
        _challenges.DidNotReceive().Add(Arg.Any<OtpChallenge>());
        await _lockout.Received(1).RecordFailureAsync(_admin.Id, _clock.GetUtcNow(), ct);
    }

    [Fact]
    public async Task Browser_login_issues_a_dedicated_challenge_after_a_valid_password()
    {
        var handler = new BeginAdminWebLoginHandler(_admins, new AdminPasswordCheck(_passwords), _lockout,
            _challenges, _generator, _otpHasher, _protector, _clock, _profiles);
        var ct = TestContext.Current.CancellationToken;
        _generator.NextAdminCode().Returns("384210");
        _otpHasher.Hash("384210").Returns("stored-test-hash");
        _protector.Protect("384210").Returns("protected-test-code");

        var result = await handler.Handle(new BeginAdminWebLoginCommand(RawPhone, Password, null), ct);

        result.IsSuccess.ShouldBeTrue();
        _challenges.Received(1).Add(Arg.Is<OtpChallenge>(challenge =>
            challenge.Id == result.Value.ChallengeId && challenge.Purpose == Dokoon.Modules.Identity.Contracts.OtpPurpose.AdminWebLogin));
    }

    [Fact]
    public async Task Sensitive_confirmation_returns_the_lock_when_the_failure_reaches_the_limit()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = _clock.GetUtcNow();
        var actor = User.Register(Phone, now);
        _users.GetByIdAsync(actor.Id, ct).Returns(actor);
        _lockout.GetLockedUntilAsync(_admin.Id, now, ct).Returns((DateTimeOffset?)null, now + AdminPasswordPolicy.LockDuration);
        var options = Options.Create(new AdminPanelOptions
        {
            Assignments = { [_admin.Id.ToString()] = new AdminPanelAssignment { Role = "super" } },
        });
        var access = new AdminPanelAccess(options, _admins, _users, new AdminPasswordCheck(_passwords), _lockout, _clock);

        var result = await access.VerifyAsync(actor.Id, "incorrect", ct);

        result.Error.Code.ShouldBe("LOCKED");
        result.Error.RetryAfterSec.ShouldBe((int)AdminPasswordPolicy.LockDuration.TotalSeconds);
        await _lockout.Received(1).RecordFailureAsync(_admin.Id, now, ct);
    }

    private AdminSignInCommandHandler SignInHandler() => new(
        new OtpVerifier(_challenges, _gate, _otpHasher, _clock), _admins, _passwords, _lockout, _setup,
        new SessionIssuer(_users, _sessions, _tokens, _clock), _audit, _clock);

    private ValueTask<Result<AdminSignInResult>> SignIn(string code = "4821", string? password = Password)
        => SignInHandler().Handle(new AdminSignInCommand(RawPhone, code, password, "panel"), CancellationToken.None);

    [Fact]
    public async Task Sign_in_needs_both_sms_code_and_password()
    {
        var ok = await SignIn();

        ok.IsSuccess.ShouldBeTrue();
        ok.Value.Tokens!.AccessToken.ShouldBe("plain-access");
        ok.Value.SetupToken.ShouldBeNull();
        ok.Value.Permissions.ShouldBe([AdminPermissions.UsersView]);
        _sessions.Received(1).Add(Arg.Is<Session>(s => s.Audience == Audience.Admin && s.DeviceId == "panel"));
        await _lockout.Received(1).ResetAsync(_admin.Id, Arg.Any<CancellationToken>());
        _audit.Received(1).Record(Arg.Is<AuditEntry>(e => e.Action == AuditActions.AdminSignedIn));
    }

    [Fact]
    public async Task A_missing_password_is_refused_for_an_admin_that_has_one()
    {
        (await SignIn(password: null)).Error.ShouldBe(AdminErrors.SignInFailed);
        _sessions.DidNotReceive().Add(Arg.Any<Session>());
    }

    [Fact]
    public async Task Wrong_password_and_wrong_code_give_the_same_response()
    {
        var wrongPassword = await SignIn(password: "not-the-password-at-all");
        var wrongCode = await SignIn(code: "0000");

        wrongPassword.Error.ShouldBe(AdminErrors.SignInFailed);
        wrongCode.Error.ShouldBe(AdminErrors.SignInFailed);
        _sessions.DidNotReceive().Add(Arg.Any<Session>());
    }

    [Fact]
    public async Task A_wrong_password_counts_a_failure()
    {
        await SignIn(password: "not-the-password-at-all");

        await _lockout.Received(1).RecordFailureAsync(_admin.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_locked_admin_is_refused_even_with_the_right_password_and_the_same_answer()
    {
        _lockout.IsLockedAsync(_admin.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);

        (await SignIn()).Error.ShouldBe(AdminErrors.SignInFailed);
        _passwords.DidNotReceive().Verify(Arg.Any<string>(), Arg.Any<string>());
        _sessions.DidNotReceive().Add(Arg.Any<Session>());
    }

    [Fact]
    public async Task A_phone_that_is_not_an_admin_gets_the_same_answer_after_a_right_code()
    {
        _admins.GetByPhoneAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>()).Returns((AdminUser?)null);

        (await SignIn()).Error.ShouldBe(AdminErrors.SignInFailed);
        _sessions.DidNotReceive().Add(Arg.Any<Session>());
    }

    [Fact]
    public async Task New_admin_must_set_a_password_on_first_sign_in()
    {
        var fresh = AdminUser.Create(Phone, [AdminPermissions.UsersView], null, Now).Value;
        _admins.GetByPhoneAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>()).Returns(fresh);

        var result = await SignIn(password: null);

        result.Value.Tokens.ShouldBeNull();
        result.Value.SetupToken.ShouldBe("setup-token");
        _sessions.DidNotReceive().Add(Arg.Any<Session>());
        await _setup.Received(1).IssueAsync(fresh.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Setting_the_first_password_starts_the_session_and_is_audited()
    {
        var fresh = AdminUser.Create(Phone, [AdminPermissions.UsersView], null, Now).Value;
        _admins.GetByIdAsync(fresh.Id, Arg.Any<CancellationToken>()).Returns(fresh);
        _setup.RedeemAsync("setup-token", Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(fresh.Id);
        var handler = new SetAdminPasswordCommandHandler(_setup, _admins, _passwords, new SessionIssuer(_users, _sessions, _tokens, _clock), _audit, _clock, _profiles, _lockout);

        var result = await handler.Handle(new SetAdminPasswordCommand("setup-token", "a-long-enough-secret", "panel"), CancellationToken.None);

        result.Value.Tokens!.AccessToken.ShouldBe("plain-access");
        fresh.PasswordHash.ShouldBe("hashed:20");
        _audit.Received(1).Record(Arg.Is<AuditEntry>(e => e.Action == AuditActions.AdminPasswordSet && e.ActorId == fresh.Id));
    }

    [Fact]
    public async Task Browser_setup_refuses_an_admin_without_an_active_panel_assignment()
    {
        var fresh = AdminUser.Create(Phone, [AdminPermissions.UsersView], null, Now).Value;
        _admins.GetByIdAsync(fresh.Id, Arg.Any<CancellationToken>()).Returns(fresh);
        _setup.RedeemAsync("setup-token", Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(fresh.Id);
        var handler = new SetAdminPasswordCommandHandler(_setup, _admins, _passwords,
            new SessionIssuer(_users, _sessions, _tokens, _clock), _audit, _clock, _profiles, _lockout);

        var result = await handler.Handle(new SetAdminPasswordCommand("setup-token", Password,
            SessionPolicy.AdminBrowserDeviceId), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(AdminErrors.SetupTokenInvalid);
        fresh.NeedsPassword.ShouldBeTrue();
        _sessions.DidNotReceive().Add(Arg.Any<Session>());
    }

    [Fact]
    public async Task Browser_setup_starts_a_browser_session_and_returns_its_assigned_profile()
    {
        var ct = TestContext.Current.CancellationToken;
        var fresh = AdminUser.Create(Phone, [AdminPermissions.UsersView], null, Now).Value;
        var profile = new AdminWebProfile(fresh.Id, "Operator", "fixture@example.invalid", "super", null);
        _profiles.GetAsync(fresh, ct).Returns(profile);
        _admins.GetByIdAsync(fresh.Id, ct).Returns(fresh);
        _setup.RedeemAsync(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), ct).Returns(fresh.Id);
        var handler = new SetAdminPasswordCommandHandler(_setup, _admins, _passwords,
            new SessionIssuer(_users, _sessions, _tokens, _clock), _audit, _clock, _profiles, _lockout);

        var command = SetAdminPasswordCommand.ForClient("setup-token", Password, "ignored-client-device", true);
        var result = await handler.Handle(command, ct);

        result.IsSuccess.ShouldBeTrue();
        result.Value.BrowserProfile.ShouldBe(profile);
        fresh.NeedsPassword.ShouldBeFalse();
        _sessions.Received(1).Add(Arg.Is<Session>(session => session.Audience == Audience.Admin &&
            session.DeviceId == SessionPolicy.AdminBrowserDeviceId));
        _audit.Received(1).Record(Arg.Is<AuditEntry>(entry => entry.Action == AuditActions.AdminPasswordSet));
        _audit.Received(1).Record(Arg.Is<AuditEntry>(entry => entry.Action == AuditActions.AdminSignedIn));

        (await handler.Handle(command, ct)).Error.ShouldBe(AdminErrors.SetupTokenInvalid);
        _sessions.Received(1).Add(Arg.Any<Session>());
        SetAdminPasswordCommand.ForClient("setup-token", Password, SessionPolicy.AdminBrowserDeviceId, false).DeviceId.ShouldBeNull();
    }

    [Fact]
    public async Task A_used_or_unknown_setup_token_is_refused()
    {
        _setup.RedeemAsync(Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns((Guid?)null);
        var handler = new SetAdminPasswordCommandHandler(_setup, _admins, _passwords, new SessionIssuer(_users, _sessions, _tokens, _clock), _audit, _clock, _profiles, _lockout);

        var result = await handler.Handle(new SetAdminPasswordCommand("setup-token", "a-long-enough-secret", null), CancellationToken.None);

        result.Error.ShouldBe(AdminErrors.SetupTokenInvalid);
        _sessions.DidNotReceive().Add(Arg.Any<Session>());
    }

    [Fact]
    public async Task Setting_a_password_on_an_admin_that_already_has_one_is_refused()
    {
        _setup.RedeemAsync("setup-token", Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(_admin.Id);
        var handler = new SetAdminPasswordCommandHandler(_setup, _admins, _passwords, new SessionIssuer(_users, _sessions, _tokens, _clock), _audit, _clock, _profiles, _lockout);

        (await handler.Handle(new SetAdminPasswordCommand("setup-token", "a-long-enough-secret", null), CancellationToken.None))
            .Error.ShouldBe(AdminErrors.SetupTokenInvalid);
        _admin.PasswordHash.ShouldBe("stored-hash");
    }

    [Fact]
    public async Task Password_change_revokes_other_sessions()
    {
        var user = User.Register(Phone, Now);
        var session = Guid.NewGuid();
        _users.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var handler = new ChangeAdminPasswordCommandHandler(
            new OtpVerifier(_challenges, _gate, _otpHasher, _clock), _admins, _users, _passwords, _lockout, _revoker, _audit, _clock);

        var result = await handler.Handle(new ChangeAdminPasswordCommand(user.Id, session, "4821", Password, "a-brand-new-secret"), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        _admin.PasswordHash.ShouldBe("hashed:18");
        await _revoker.Received(1).RevokeAllForUserExceptAsync(user.Id, session, AdminPasswordPolicy.PasswordChangedReason, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        _audit.Received(1).Record(Arg.Is<AuditEntry>(e => e.Action == AuditActions.AdminPasswordChanged));
    }

    [Fact]
    public async Task Password_change_with_a_wrong_current_password_changes_nothing()
    {
        var user = User.Register(Phone, Now);
        _users.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var handler = new ChangeAdminPasswordCommandHandler(
            new OtpVerifier(_challenges, _gate, _otpHasher, _clock), _admins, _users, _passwords, _lockout, _revoker, _audit, _clock);

        var result = await handler.Handle(new ChangeAdminPasswordCommand(user.Id, Guid.NewGuid(), "4821", "not-the-password-at-all", "a-brand-new-secret"), CancellationToken.None);

        result.Error.ShouldBe(AdminErrors.SignInFailed);
        _admin.PasswordHash.ShouldBe("stored-hash");
        await _revoker.DidNotReceiveWithAnyArgs().RevokeAllForUserExceptAsync(default, default, default!, default, default);
        await _lockout.Received(1).RecordFailureAsync(_admin.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Non_admin_phone_gets_the_generic_otp_response()
    {
        _admins.GetByPhoneAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>()).Returns((AdminUser?)null);
        var handler = new RequestAdminOtpCommandHandler(_admins, _challenges, _generator, _otpHasher, _protector, _clock);

        var stranger = await handler.Handle(new RequestAdminOtpCommand("09129990000", "10.0.0.1", null), CancellationToken.None);

        stranger.IsSuccess.ShouldBeTrue();
        stranger.Value.CodeLength.ShouldBe(OtpPolicy.CodeLength);
        _protector.DidNotReceiveWithAnyArgs().Protect(default!);
        _challenges.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task An_admin_phone_gets_a_code_by_sms()
    {
        _generator.Next().Returns("4821");
        _otpHasher.Hash("4821").Returns("hashed-4821");
        _protector.Protect("4821").Returns("protected-4821");
        var handler = new RequestAdminOtpCommandHandler(_admins, _challenges, _generator, _otpHasher, _protector, _clock);

        var result = await handler.Handle(new RequestAdminOtpCommand(RawPhone, "10.0.0.1", null), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        _challenges.Received(1).Add(Arg.Is<OtpChallenge>(c => c.DomainEvents.OfType<OtpSmsRequested>().Single().ProtectedCode == "protected-4821"));
    }
}
