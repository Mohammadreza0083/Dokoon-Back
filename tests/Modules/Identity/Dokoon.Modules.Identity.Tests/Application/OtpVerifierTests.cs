using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Identity.Tests.Application;

public sealed class OtpVerifierTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly PhoneNumber Phone = PhoneNumber.Create("09121234567").Value;
    private readonly IOtpChallengeRepository _challenges = Substitute.For<IOtpChallengeRepository>();
    private readonly IOtpAttemptGate _gate = Substitute.For<IOtpAttemptGate>();
    private readonly IOtpHasher _hasher = Substitute.For<IOtpHasher>();
    private readonly FakeTimeProvider _clock = new(Now.AddSeconds(20));

    [Fact]
    public async Task A_newer_step_up_code_neither_signs_in_nor_blocks_the_sign_in_code()
    {
        var signIn = OtpChallenge.Issue(Phone, "sign-in-hash", null, null, Now);
        var stepUp = OtpChallenge.Issue(Phone, "step-up-hash", null, null, Now.AddSeconds(30), OtpPurpose.ShebaChange);
        _challenges.GetLatestActiveAsync(Arg.Any<PhoneNumber>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>(), Arg.Any<OtpPurpose>())
            .Returns(call => call.Arg<OtpPurpose>() == OtpPurpose.SignIn ? signIn : stepUp);
        _gate.TryReserveAttemptAsync(signIn.Id, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(true);
        _hasher.Verify("4821", "sign-in-hash").Returns(true);

        var result = await new OtpVerifier(_challenges, _gate, _hasher, _clock)
            .VerifyAsync("09121234567", "4821", CancellationToken.None);

        result.Value.Value.ShouldBe(Phone.Value);
        signIn.ConsumedAt.ShouldBe(Now.AddSeconds(20));
        stepUp.ConsumedAt.ShouldBeNull();
        await _challenges.Received(1).GetLatestActiveAsync(
            Arg.Any<PhoneNumber>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>(), OtpPurpose.SignIn);
    }
}
