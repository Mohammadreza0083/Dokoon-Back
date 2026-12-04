using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Domain.Otp;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Identity.Tests.Application;

public sealed class RequestOtpCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private readonly IOtpChallengeRepository _challenges = Substitute.For<IOtpChallengeRepository>();
    private readonly IOtpCodeGenerator _generator = Substitute.For<IOtpCodeGenerator>();
    private readonly IOtpHasher _hasher = Substitute.For<IOtpHasher>();
    private readonly ISmsSender _sms = Substitute.For<ISmsSender>();
    private readonly IOtpCodeProtector _protector = Substitute.For<IOtpCodeProtector>();
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly FakeTimeProvider _clock = new(Now);

    public RequestOtpCommandHandlerTests()
    {
        _generator.Next().Returns("4821");
        _hasher.Hash("4821").Returns("hashed-4821");
        _protector.Protect("4821").Returns("protected-4821");
    }

    private RequestOtpCommandHandler Handler() => new(_challenges, _generator, _hasher, _sms, _protector, _users, _clock);

    private static RequestOtpCommand Command(string phone = "09121234567") => new(phone, "10.0.0.1", "device-1");

    [Fact]
    public async Task Sends_a_new_code_and_stores_only_its_hash()
    {
        var result = await Handler().Handle(Command(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(new OtpRequested((int)OtpPolicy.ResendAfter.TotalSeconds, OtpPolicy.CodeLength));
        _challenges.Received(1).Add(Arg.Is<OtpChallenge>(c =>
            c.Phone == "09121234567" && c.CodeHash == "hashed-4821" && c.ClientIp == "10.0.0.1"
            && c.DeviceId == "device-1" && c.ExpiresAt == Now + OtpPolicy.Lifetime
            && c.DomainEvents.OfType<OtpSmsRequested>().Single().ProtectedCode == "protected-4821"));

        // E3 T5: the SMS leaves through the outbox after commit, never from inside the transaction.
        await _sms.DidNotReceiveWithAnyArgs().SendOtpAsync(default!, default!, default);
    }

    [Fact]
    public async Task Normalizes_persian_digits_and_international_prefix()
    {
        var result = await Handler().Handle(Command("+98 \u06F9\u06F1\u06F2 123 4567"), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        _challenges.Received(1).Add(Arg.Is<OtpChallenge>(c => c.Phone == "09121234567"));
    }

    [Fact]
    public async Task Rejects_an_invalid_phone_without_sending_anything()
    {
        var result = await Handler().Handle(Command("12345"), CancellationToken.None);

        result.Error.Code.ShouldBe("PHONE_INVALID");
        _challenges.DidNotReceive().Add(Arg.Any<OtpChallenge>());
        await _sms.DidNotReceiveWithAnyArgs().SendOtpAsync(default!, default!, default);
    }

    [Fact]
    public async Task Refuses_a_resend_inside_the_cooldown()
    {
        var phone = PhoneNumber.Create("09121234567").Value;
        _challenges.GetLatestAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>())
            .Returns(OtpChallenge.Issue(phone, "h", null, null, Now.AddSeconds(-30)));

        var result = await Handler().Handle(Command(), CancellationToken.None);

        result.Error.ShouldBe(OtpErrors.ResendTooSoon);
        await _sms.DidNotReceiveWithAnyArgs().SendOtpAsync(default!, default!, default);
    }

    [Fact]
    public async Task Allows_a_resend_after_the_cooldown()
    {
        var phone = PhoneNumber.Create("09121234567").Value;
        _challenges.GetLatestAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>())
            .Returns(OtpChallenge.Issue(phone, "h", null, null, Now - OtpPolicy.ResendAfter));

        (await Handler().Handle(Command(), CancellationToken.None)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Throttles_per_phone_within_the_window()
    {
        _challenges.CountIssuedSinceAsync(Arg.Any<PhoneNumber>(), Now - OtpPolicy.ThrottleWindow, Arg.Any<CancellationToken>())
            .Returns(OtpPolicy.MaxPerPhone);

        (await Handler().Handle(Command(), CancellationToken.None)).Error.ShouldBe(OtpErrors.Throttled);
    }

    [Fact]
    public async Task Throttles_per_client_address_so_rotating_phones_does_not_help()
    {
        _challenges.CountIssuedFromIpSinceAsync("10.0.0.1", Now - OtpPolicy.ThrottleWindow, Arg.Any<CancellationToken>())
            .Returns(OtpPolicy.MaxPerIp);

        (await Handler().Handle(Command(), CancellationToken.None)).Error.ShouldBe(OtpErrors.Throttled);
    }

    [Fact]
    public async Task Throttles_per_device()
    {
        _challenges.CountIssuedFromDeviceSinceAsync("device-1", Now - OtpPolicy.ThrottleWindow, Arg.Any<CancellationToken>())
            .Returns(OtpPolicy.MaxPerDevice);

        (await Handler().Handle(Command(), CancellationToken.None)).Error.ShouldBe(OtpErrors.Throttled);
    }

    [Fact]
    public async Task Missing_ip_and_device_skip_only_those_limits()
    {
        var result = await Handler().Handle(new RequestOtpCommand("09121234567", null, null), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        await _challenges.DidNotReceiveWithAnyArgs().CountIssuedFromIpSinceAsync(default!, default, default);
        await _challenges.DidNotReceiveWithAnyArgs().CountIssuedFromDeviceSinceAsync(default!, default, default);
    }

    [Fact]
    public async Task Serializes_per_phone_before_it_reads_the_cooldown_and_counters()
    {
        await Handler().Handle(Command(), CancellationToken.None);

        Received.InOrder(() =>
        {
            _challenges.LockPhoneForIssueAsync(Arg.Is<PhoneNumber>(p => p.Value == "09121234567"), Arg.Any<CancellationToken>());
            _challenges.GetLatestAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>());
            _challenges.CountIssuedSinceAsync(Arg.Any<PhoneNumber>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
        });
    }
}

/// <summary>E3 T1: a suspended number is answered like any other, but gets nothing.</summary>
public sealed class RequestOtpForSuspendedUserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
    private readonly IOtpChallengeRepository _challenges = Substitute.For<IOtpChallengeRepository>();
    private readonly IOtpCodeGenerator _generator = Substitute.For<IOtpCodeGenerator>();
    private readonly IOtpHasher _hasher = Substitute.For<IOtpHasher>();
    private readonly ISmsSender _sms = Substitute.For<ISmsSender>();
    private readonly IOtpCodeProtector _protector = Substitute.For<IOtpCodeProtector>();
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly FakeTimeProvider _clock = new(Now);

    public RequestOtpForSuspendedUserTests()
    {
        _generator.Next().Returns("4821");
        _hasher.Hash("4821").Returns("hashed-4821");
        _protector.Protect("4821").Returns("protected-4821");
    }

    private RequestOtpCommandHandler Handler() => new(_challenges, _generator, _hasher, _sms, _protector, _users, _clock);

    private static RequestOtpCommand Command() => new("09121234567", "10.0.0.1", "device-1");

    private void Existing(Action<Dokoon.Modules.Identity.Domain.Users.User>? change = null)
    {
        var user = Dokoon.Modules.Identity.Domain.Users.User.Register(PhoneNumber.Create("09121234567").Value, Now.AddDays(-10));
        change?.Invoke(user);
        _users.GetByPhoneAsync(Arg.Is<PhoneNumber>(p => p.Value == "09121234567"), Arg.Any<CancellationToken>()).Returns(user);
    }

    [Fact]
    public async Task Suspended_user_cannot_request_a_new_otp()
    {
        Existing(u => u.Suspend());

        await Handler().Handle(Command(), CancellationToken.None);

        _challenges.DidNotReceive().Add(Arg.Any<OtpChallenge>());
        await _sms.DidNotReceiveWithAnyArgs().SendOtpAsync(default!, default!, default);
    }

    [Fact]
    public async Task Suspended_user_gets_the_same_response_as_unknown()
    {
        var unknown = await Handler().Handle(Command(), CancellationToken.None);
        Existing(u => u.Suspend());

        var suspended = await Handler().Handle(Command(), CancellationToken.None);

        suspended.IsSuccess.ShouldBeTrue();
        suspended.Value.ShouldBe(unknown.Value);
    }

    [Fact]
    public async Task An_active_existing_user_still_gets_a_code()
    {
        Existing();

        var result = await Handler().Handle(Command(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        _challenges.Received(1).Add(Arg.Is<OtpChallenge>(c => c.DomainEvents.OfType<OtpSmsRequested>().Any()));
    }
}
