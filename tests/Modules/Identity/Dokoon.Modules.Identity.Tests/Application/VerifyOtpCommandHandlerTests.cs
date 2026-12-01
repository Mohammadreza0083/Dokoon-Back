using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.Modules.Identity.Domain.Otp;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Identity.Tests.Application;

public sealed class VerifyOtpCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly PhoneNumber Phone = PhoneNumber.Create("09121234567").Value;
    private readonly IOtpChallengeRepository _challenges = Substitute.For<IOtpChallengeRepository>();
    private readonly IOtpAttemptGate _gate = Substitute.For<IOtpAttemptGate>();
    private readonly IOtpHasher _hasher = Substitute.For<IOtpHasher>();
    private readonly FakeTimeProvider _clock = new(Now.AddSeconds(20));
    private readonly OtpChallenge _challenge = OtpChallenge.Issue(Phone, "hashed-4821", null, null, Now);

    public VerifyOtpCommandHandlerTests()
    {
        _challenges.GetLatestActiveAsync(Arg.Any<PhoneNumber>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(_challenge);
        _gate.TryReserveAttemptAsync(_challenge.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        _hasher.Verify("4821", "hashed-4821").Returns(true);
    }

    private VerifyOtpCommandHandler Handler() => new(_challenges, _gate, _hasher, _clock);

    [Fact]
    public async Task The_right_code_verifies_the_phone_and_consumes_the_challenge()
    {
        var result = await Handler().Handle(new VerifyOtpCommand("09121234567", "4821", null), CancellationToken.None);

        result.Value.ShouldBe(new OtpVerified("09121234567"));
        _challenge.ConsumedAt.ShouldBe(Now.AddSeconds(20));
    }

    [Fact]
    public async Task Persian_digits_in_the_code_are_accepted()
    {
        var result = await Handler().Handle(new VerifyOtpCommand("09121234567", "\u06F4\u06F8\u06F2\u06F1", null), CancellationToken.None);
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task A_wrong_code_fails_and_does_not_consume()
    {
        var result = await Handler().Handle(new VerifyOtpCommand("09121234567", "0000", null), CancellationToken.None);

        result.Error.ShouldBe(OtpErrors.Invalid);
        _challenge.ConsumedAt.ShouldBeNull();
    }

    [Fact]
    public async Task The_attempt_is_reserved_before_the_code_is_compared()
    {
        await Handler().Handle(new VerifyOtpCommand("09121234567", "0000", null), CancellationToken.None);

        Received.InOrder(() =>
        {
            _gate.TryReserveAttemptAsync(_challenge.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
            _hasher.Verify(Arg.Any<string>(), Arg.Any<string>());
        });
    }

    [Fact]
    public async Task When_no_attempt_is_left_even_the_right_code_fails_without_comparing()
    {
        _gate.TryReserveAttemptAsync(_challenge.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(false);

        var result = await Handler().Handle(new VerifyOtpCommand("09121234567", "4821", null), CancellationToken.None);

        result.Error.ShouldBe(OtpErrors.TooManyAttempts);
        _hasher.DidNotReceiveWithAnyArgs().Verify(default!, default!);
    }

    [Fact]
    public async Task Without_an_active_challenge_the_answer_is_the_same_as_a_wrong_code()
    {
        _challenges.GetLatestActiveAsync(Arg.Any<PhoneNumber>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns((OtpChallenge?)null);

        var result = await Handler().Handle(new VerifyOtpCommand("09121234567", "4821", null), CancellationToken.None);

        result.Error.ShouldBe(OtpErrors.Invalid);
    }

    [Fact]
    public async Task An_invalid_phone_fails_like_a_wrong_code_so_nothing_is_revealed()
    {
        var result = await Handler().Handle(new VerifyOtpCommand("abc", "4821", null), CancellationToken.None);
        result.Error.ShouldBe(OtpErrors.Invalid);
    }
}
