using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Identity.Tests.Application;

public sealed class SessionIssuerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly PhoneNumber Phone = PhoneNumber.Create("09121234567").Value;
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly ISessionRepository _sessions = Substitute.For<ISessionRepository>();
    private readonly ITokenService _tokens = Substitute.For<ITokenService>();
    private readonly FakeTimeProvider _clock = new(Now);

    public SessionIssuerTests()
    {
        _tokens.NewToken().Returns("plain-access", "plain-refresh");
        _tokens.Hash(Arg.Any<string>()).Returns(call => "h:" + call.Arg<string>());
    }

    private SessionIssuer Issuer() => new(_users, _sessions, _tokens, _clock);

    [Fact]
    public async Task A_new_phone_is_registered_and_gets_a_session_that_holds_only_hashes()
    {
        var result = await Issuer().IssueAsync(Phone, Audience.Customer, "device-1", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.AccessToken.ShouldBe("plain-access");
        result.Value.RefreshToken.ShouldBe("plain-refresh");
        result.Value.ExpiresInSec.ShouldBe(900);
        result.Value.IsNewUser.ShouldBeTrue();
        _users.Received(1).Add(Arg.Is<User>(u => u.Phone == "09121234567" && u.Id == result.Value.UserId));
        _sessions.Received(1).Add(Arg.Is<Session>(s =>
            s.UserId == result.Value.UserId && s.Audience == Audience.Customer && s.DeviceId == "device-1"
            && s.AccessTokenHash == "h:plain-access" && s.RefreshTokenHash == "h:plain-refresh"));
    }

    [Fact]
    public async Task An_existing_user_is_reused_and_not_reported_as_new()
    {
        var existing = User.Register(Phone, Now.AddDays(-3));
        _users.GetByPhoneAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>()).Returns(existing);

        var result = await Issuer().IssueAsync(Phone, Audience.Restaurant, null, CancellationToken.None);

        result.Value.IsNewUser.ShouldBeFalse();
        result.Value.UserId.ShouldBe(existing.Id);
        _users.DidNotReceiveWithAnyArgs().Add(default!);
        _sessions.Received(1).Add(Arg.Is<Session>(s => s.Audience == Audience.Restaurant && s.UserId == existing.Id));
    }

    [Fact]
    public async Task A_suspended_user_gets_no_session_and_no_token_is_generated()
    {
        var suspended = User.Register(Phone, Now.AddDays(-3));
        suspended.Suspend();
        _users.GetByPhoneAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>()).Returns(suspended);

        var result = await Issuer().IssueAsync(Phone, Audience.Customer, null, CancellationToken.None);

        result.Error.Kind.ShouldBe(ErrorKind.Forbidden);
        _sessions.DidNotReceiveWithAnyArgs().Add(default!);
        _tokens.DidNotReceive().NewToken();
    }
}
