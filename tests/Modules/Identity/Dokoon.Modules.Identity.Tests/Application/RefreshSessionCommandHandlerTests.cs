using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.RefreshSession;
using Dokoon.Modules.Identity.Application.SignIn;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Identity.Tests.Application;

public sealed class RefreshSessionCommandHandlerTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private readonly ISessionRepository _sessions = Substitute.For<ISessionRepository>();
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly ISessionRevoker _revoker = Substitute.For<ISessionRevoker>();
    private readonly ITokenService _tokens = Substitute.For<ITokenService>();
    private readonly FakeTimeProvider _clock = new(Start.AddMinutes(20));
    private readonly User _user = User.Register(PhoneNumber.Create("09121234567").Value, Start.AddDays(-1));
    private readonly Session _current;

    public RefreshSessionCommandHandlerTests()
    {
        _current = Session.Start(_user.Id, Audience.Customer, "h:old-access", "h:old-refresh", "device-1", Start);
        _tokens.NewToken().Returns("new-access", "new-refresh");
        _tokens.Hash(Arg.Any<string>()).Returns(call => "h:" + call.Arg<string>());
        _sessions.GetByRefreshHashForUpdateAsync("h:old-refresh", Arg.Any<CancellationToken>()).Returns(_current);
        _users.GetByIdAsync(_user.Id, Arg.Any<CancellationToken>()).Returns(_user);
    }

    private RefreshSessionCommandHandler Handler() => new(_sessions, _users, _revoker, _tokens, _clock);

    private ValueTask<Dokoon.SharedKernel.Result<Dokoon.Modules.Identity.Application.Sessions.SessionTokens>> Refresh(string token)
        => Handler().Handle(new RefreshSessionCommand(token), CancellationToken.None);

    [Fact]
    public async Task A_valid_refresh_token_returns_a_new_pair_and_retires_the_old_generation()
    {
        var result = await Refresh("old-refresh");

        result.Value.AccessToken.ShouldBe("new-access");
        result.Value.RefreshToken.ShouldBe("new-refresh");
        result.Value.ExpiresInSec.ShouldBe(900);
        result.Value.IsNewUser.ShouldBeFalse();
        result.Value.UserId.ShouldBe(_user.Id);
        _current.RotatedAt.ShouldBe(Start.AddMinutes(20));
        _sessions.Received(1).Add(Arg.Is<Session>(s =>
            s.FamilyId == _current.FamilyId && s.AccessTokenHash == "h:new-access" && s.RefreshTokenHash == "h:new-refresh"));
    }

    [Fact]
    public async Task The_token_is_looked_up_by_its_hash_never_in_plain_form()
    {
        await Refresh("old-refresh");

        await _sessions.Received(1).GetByRefreshHashForUpdateAsync("h:old-refresh", Arg.Any<CancellationToken>());
        await _sessions.DidNotReceive().GetByRefreshHashForUpdateAsync("old-refresh", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_unknown_token_is_unauthorized_without_revoking_anything()
    {
        var result = await Refresh("never-issued");

        result.Error.ShouldBe(CommonErrors.Unauthorized);
        await _revoker.DidNotReceiveWithAnyArgs().RevokeFamilyExceptAsync(default, default, default!, default, default);
    }

    [Fact]
    public async Task An_expired_refresh_token_is_unauthorized()
    {
        _clock.SetUtcNow(Start.AddDays(31));

        (await Refresh("old-refresh")).Error.ShouldBe(CommonErrors.Unauthorized);
        _sessions.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task A_revoked_session_is_unauthorized_and_does_not_trigger_a_family_revocation()
    {
        _current.Revoke("logout", Start.AddMinutes(5));

        (await Refresh("old-refresh")).Error.ShouldBe(CommonErrors.Unauthorized);
        await _revoker.DidNotReceiveWithAnyArgs().RevokeFamilyExceptAsync(default, default, default!, default, default);
    }

    [Fact]
    public async Task Reusing_an_already_rotated_token_revokes_the_whole_family_and_answers_like_any_bad_token()
    {
        _current.Rotate("h:a2", "h:r2", Start.AddMinutes(10));

        var result = await Refresh("old-refresh");

        result.Error.ShouldBe(CommonErrors.Unauthorized);
        await _revoker.Received(1).RevokeFamilyExceptAsync(
            _current.FamilyId, _current.Id, "refresh_reuse", Start.AddMinutes(20), Arg.Any<CancellationToken>());
        _sessions.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task A_suspended_user_cannot_refresh()
    {
        _user.Suspend();

        (await Refresh("old-refresh")).Error.ShouldBe(CommonErrors.Unauthorized);
        _sessions.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task A_session_whose_user_is_gone_is_unauthorized()
    {
        _users.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((User?)null);

        (await Refresh("old-refresh")).Error.ShouldBe(CommonErrors.Unauthorized);
    }

    [Fact]
    public async Task A_token_of_another_app_is_refused_without_rotating_it()
    {
        var result = await Handler().Handle(new RefreshSessionCommand("old-refresh", ClientApp.Restaurant), CancellationToken.None);

        result.Error.ShouldBe(CommonErrors.Unauthorized);
        _current.RotatedAt.ShouldBeNull();
        _sessions.DidNotReceiveWithAnyArgs().Add(default!);
        await _revoker.DidNotReceiveWithAnyArgs().RevokeFamilyExceptAsync(default, default, default!, default, default);
    }

    [Fact]
    public async Task A_token_of_the_same_app_rotates()
        => (await Handler().Handle(new RefreshSessionCommand("old-refresh", ClientApp.Customer), CancellationToken.None)).IsSuccess.ShouldBeTrue();
}
