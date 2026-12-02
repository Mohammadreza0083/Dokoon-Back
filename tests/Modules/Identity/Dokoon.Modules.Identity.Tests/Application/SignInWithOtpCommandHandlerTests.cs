using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.SignIn;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Identity.Tests.Application;

public sealed class SignInWithOtpCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly PhoneNumber Phone = PhoneNumber.Create("09121234567").Value;
    private readonly IOtpChallengeRepository _challenges = Substitute.For<IOtpChallengeRepository>();
    private readonly IOtpAttemptGate _gate = Substitute.For<IOtpAttemptGate>();
    private readonly IOtpHasher _hasher = Substitute.For<IOtpHasher>();
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly ISessionRepository _sessions = Substitute.For<ISessionRepository>();
    private readonly ITokenService _tokens = Substitute.For<ITokenService>();
    private readonly IPartnerStatusReader _partners = Substitute.For<IPartnerStatusReader>();
    private readonly FakeTimeProvider _clock = new(Now.AddSeconds(20));
    private readonly OtpChallenge _challenge = OtpChallenge.Issue(Phone, "hashed-4821", null, null, Now);

    public SignInWithOtpCommandHandlerTests()
    {
        _challenges.GetLatestActiveAsync(Arg.Any<PhoneNumber>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(_challenge);
        _gate.TryReserveAttemptAsync(_challenge.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        _hasher.Verify("4821", "hashed-4821").Returns(true);
        _tokens.NewToken().Returns("plain-access", "plain-refresh");
        _tokens.Hash(Arg.Any<string>()).Returns(call => "h:" + call.Arg<string>());
        _partners.RestaurantStatusAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns("needs_docs");
        _partners.CourierStatusAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns("approved");
    }

    private SignInWithOtpCommandHandler Handler() => new(
        new OtpVerifier(_challenges, _gate, _hasher, _clock),
        new SessionIssuer(_users, _sessions, _tokens, _clock),
        _partners);

    private ValueTask<Result<SignedIn>> SignIn(string code, ClientApp app = ClientApp.Customer)
        => Handler().Handle(new SignInWithOtpCommand(" 0912 123 4567 ", code, "device-1", app), CancellationToken.None);

    [Fact]
    public async Task The_right_code_starts_a_customer_session_for_the_canonical_phone()
    {
        var result = await SignIn("4821");

        result.Value.Phone.ShouldBe("09121234567");
        result.Value.Tokens.AccessToken.ShouldBe("plain-access");
        result.Value.Tokens.RefreshToken.ShouldBe("plain-refresh");
        result.Value.Tokens.IsNewUser.ShouldBeTrue();
        result.Value.PartnerStatus.ShouldBeNull();
        _challenge.ConsumedAt.ShouldNotBeNull();
        _sessions.Received(1).Add(Arg.Is<Session>(s => s.Audience == Audience.Customer && s.DeviceId == "device-1"));
    }

    [Theory]
    [InlineData(ClientApp.Restaurant, "needs_docs")]
    [InlineData(ClientApp.Courier, "approved")]
    public async Task Partner_apps_get_their_own_audience_and_onboarding_status(ClientApp app, string status)
    {
        var result = await SignIn("4821", app);

        result.Value.PartnerStatus.ShouldBe(status);
        _sessions.Received(1).Add(Arg.Is<Session>(s => s.Audience == app.ToAudience()));
    }

    [Fact]
    public async Task A_wrong_code_starts_nothing()
    {
        var result = await SignIn("0000");

        result.Error.ShouldBe(OtpErrors.Invalid);
        _users.DidNotReceiveWithAnyArgs().Add(default!);
        _sessions.DidNotReceiveWithAnyArgs().Add(default!);
        _tokens.DidNotReceive().NewToken();
    }

    [Fact]
    public async Task Out_of_attempts_is_reported_as_such()
    {
        _gate.TryReserveAttemptAsync(Arg.Any<Guid>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(false);

        (await SignIn("4821")).Error.ShouldBe(OtpErrors.TooManyAttempts);
    }

    [Fact]
    public async Task A_suspended_user_is_refused_after_a_right_code()
    {
        var suspended = User.Register(Phone, Now.AddDays(-1));
        suspended.Suspend();
        _users.GetByPhoneAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>()).Returns(suspended);

        (await SignIn("4821")).Error.Kind.ShouldBe(ErrorKind.Forbidden);
        _sessions.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Theory]
    [InlineData(ClientApp.Customer, Audience.Customer)]
    [InlineData(ClientApp.Restaurant, Audience.Restaurant)]
    [InlineData(ClientApp.Courier, Audience.Courier)]
    public void Each_app_maps_to_its_audience(ClientApp app, Audience audience) => app.ToAudience().ShouldBe(audience);
}

public sealed class SignInWithOtpCommandValidatorTests
{
    private static readonly SignInWithOtpCommandValidator Validator = new();

    [Fact]
    public void A_complete_command_is_valid()
        => Validator.Validate(new SignInWithOtpCommand("09121234567", "\u06F4\u06F8\u06F2\u06F1", "device-1", ClientApp.Courier)).IsValid.ShouldBeTrue();

    public static TheoryData<string, string, string?, ClientApp> Invalid => new()
    {
        { "", "4821", null, ClientApp.Customer },                                 // no phone
        { new string('9', 33), "4821", null, ClientApp.Customer },                // phone too long
        { "09121234567", "482", null, ClientApp.Customer },                       // too short
        { "09121234567", "48a1", null, ClientApp.Customer },                      // not digits
        { "09121234567", "4821", new string('d', 129), ClientApp.Customer },      // device id too long
        { "09121234567", "4821", null, (ClientApp)42 },                           // unknown app
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public void Bad_input_is_rejected(string phone, string code, string? deviceId, ClientApp app)
        => Validator.Validate(new SignInWithOtpCommand(phone, code, deviceId, app)).IsValid.ShouldBeFalse();
}
