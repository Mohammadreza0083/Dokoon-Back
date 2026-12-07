using Dokoon.Modules.Identity.Domain.Otp;

namespace Dokoon.Modules.Identity.Tests.Domain;

/// <summary>E3 T5 (B-11): the challenge asks for its SMS through a domain event (outbox).</summary>
public sealed class OtpSmsRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
    private static readonly PhoneNumber Phone = PhoneNumber.Create("09121234567").Value;

    [Fact]
    public void Requesting_the_sms_raises_one_event_with_the_protected_code()
    {
        var challenge = OtpChallenge.Issue(Phone, "hash", null, null, Now);

        challenge.RequestSms("protected-value", Now);

        var e = challenge.DomainEvents.OfType<OtpSmsRequested>().ShouldHaveSingleItem();
        e.ChallengeId.ShouldBe(challenge.Id);
        e.Phone.ShouldBe("09121234567");
        e.ProtectedCode.ShouldBe("protected-value");
        e.OccurredAt.ShouldBe(Now);
        e.EventId.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public void A_challenge_asks_for_its_sms_only_once()
    {
        var challenge = OtpChallenge.Issue(Phone, "hash", null, null, Now);

        challenge.RequestSms("protected-value", Now);
        challenge.RequestSms("protected-value", Now);

        challenge.DomainEvents.OfType<OtpSmsRequested>().Count().ShouldBe(1);
    }

    [Fact]
    public void The_event_never_prints_the_phone_or_the_code()
    {
        var e = new OtpSmsRequested(Guid.NewGuid(), Now, Guid.NewGuid(), "09121234567", "protected-value");

        e.ToString().ShouldNotContain("09121234567");
        e.ToString().ShouldNotContain("protected-value");
    }
}
