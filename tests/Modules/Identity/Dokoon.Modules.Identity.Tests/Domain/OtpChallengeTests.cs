using Dokoon.Modules.Identity.Domain.Otp;

namespace Dokoon.Modules.Identity.Tests.Domain;

public sealed class OtpChallengeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly PhoneNumber Phone = PhoneNumber.Create("09121234567").Value;

    private static OtpChallenge NewChallenge() => OtpChallenge.Issue(Phone, "hash", "10.0.0.1", "device-1", Now);

    [Fact]
    public void Issue_stores_the_canonical_phone_the_hash_and_a_two_minute_expiry()
    {
        var challenge = NewChallenge();

        challenge.Id.ShouldNotBe(Guid.Empty);
        challenge.Phone.ShouldBe("09121234567");
        challenge.CodeHash.ShouldBe("hash");
        challenge.ClientIp.ShouldBe("10.0.0.1");
        challenge.DeviceId.ShouldBe("device-1");
        challenge.CreatedAt.ShouldBe(Now);
        challenge.ExpiresAt.ShouldBe(Now + OtpPolicy.Lifetime);
        challenge.Attempts.ShouldBe(0);
        challenge.ConsumedAt.ShouldBeNull();
    }

    [Fact]
    public void A_fresh_challenge_can_be_tried()
        => NewChallenge().EnsureCanBeTried(Now.AddSeconds(30)).IsSuccess.ShouldBeTrue();

    [Fact]
    public void An_expired_challenge_cannot_be_tried()
        => NewChallenge().EnsureCanBeTried(Now + OtpPolicy.Lifetime).Error.ShouldBe(OtpErrors.Expired);

    [Fact]
    public void A_consumed_challenge_cannot_be_tried_or_consumed_again()
    {
        var challenge = NewChallenge();
        challenge.Consume(Now.AddSeconds(10)).IsSuccess.ShouldBeTrue();

        challenge.ConsumedAt.ShouldBe(Now.AddSeconds(10));
        challenge.EnsureCanBeTried(Now.AddSeconds(20)).Error.ShouldBe(OtpErrors.Invalid);
        challenge.Consume(Now.AddSeconds(20)).Error.ShouldBe(OtpErrors.Invalid);
    }

    [Fact]
    public void An_expired_challenge_cannot_be_consumed()
        => NewChallenge().Consume(Now + OtpPolicy.Lifetime).Error.ShouldBe(OtpErrors.Expired);

    [Fact]
    public void Resend_is_refused_until_the_cooldown_has_passed()
    {
        var challenge = NewChallenge();
        challenge.CanResend(Now + OtpPolicy.ResendAfter - TimeSpan.FromSeconds(1)).ShouldBeFalse();
        challenge.CanResend(Now + OtpPolicy.ResendAfter).ShouldBeTrue();
    }

    [Fact]
    public void Policy_matches_the_design()
    {
        OtpPolicy.CodeLength.ShouldBe(4);
        OtpPolicy.MaxAttempts.ShouldBe(5);
        OtpPolicy.Lifetime.ShouldBe(TimeSpan.FromMinutes(2));
    }
}
