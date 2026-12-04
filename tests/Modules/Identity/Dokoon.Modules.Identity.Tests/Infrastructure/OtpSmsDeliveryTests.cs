using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Identity.Tests.Infrastructure;

/// <summary>E3 T5 (B-11): the code is encrypted in the outbox and sent only by the consumer.</summary>
public sealed class OtpSmsDeliveryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly EphemeralDataProtectionProvider _keys = new();

    private DataProtectionOtpCodeProtector Protector(TimeProvider? clock = null) => new(_keys, clock ?? TimeProvider.System);

    [Fact]
    public void Outbox_payload_has_no_plain_code()
    {
        var protectedCode = Protector().Protect("4821");

        protectedCode.ShouldNotContain("4821");
        Protector().Unprotect(protectedCode).ShouldBe("4821");
    }

    [Fact]
    public void A_tampered_value_unprotects_to_null()
    {
        var protectedCode = Protector().Protect("4821");

        Protector().Unprotect(protectedCode[..^2] + "xx").ShouldBeNull();
        Protector().Unprotect("not-protected-at-all").ShouldBeNull();
    }

    [Fact]
    public void A_value_protected_for_another_purpose_is_refused()
    {
        var foreign = _keys.CreateProtector("Some.Other.Purpose").Protect("4821");

        Protector().Unprotect(foreign).ShouldBeNull();
    }

    [Fact]
    public void The_protected_code_expires_with_the_otp()
    {
        var past = new FakeTimeProvider(DateTimeOffset.UtcNow - OtpPolicy.Lifetime - TimeSpan.FromMinutes(1));
        var stale = Protector(past).Protect("4821");

        Protector().Unprotect(stale).ShouldBeNull();
    }

    private static OtpSmsRequested Event(string protectedCode)
        => new(Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), "09121234567", protectedCode);

    [Fact]
    public async Task The_consumer_sends_the_unprotected_code()
    {
        var sms = new FakeSmsSender();
        var consumer = new OtpSmsConsumer(sms, Protector(), NullLogger<OtpSmsConsumer>.Instance);

        await consumer.HandleAsync(Event(Protector().Protect("4821")), Ct);

        sms.Sent.ShouldBe([("09121234567", "4821")]);
    }

    [Fact]
    public async Task An_expired_code_is_dropped_without_sending_or_throwing()
    {
        var sms = new FakeSmsSender();
        var consumer = new OtpSmsConsumer(sms, Protector(), NullLogger<OtpSmsConsumer>.Instance);
        var stale = Protector(new FakeTimeProvider(DateTimeOffset.UtcNow.AddHours(-1))).Protect("4821");

        await consumer.HandleAsync(Event(stale), Ct);

        sms.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_provider_failure_propagates_so_the_outbox_retries()
    {
        var sms = Substitute.For<ISmsSender>();
        sms.SendOtpAsync(Arg.Any<PhoneNumber>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new SmsDeliveryException("Kavenegar", 500)));
        var consumer = new OtpSmsConsumer(sms, Protector(), NullLogger<OtpSmsConsumer>.Instance);

        await Should.ThrowAsync<SmsDeliveryException>(() => consumer.HandleAsync(Event(Protector().Protect("4821")), Ct));
    }
}
