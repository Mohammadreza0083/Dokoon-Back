using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Tests.Domain;

public sealed class OtpPurposeTests
{
    private static readonly PhoneNumber Phone = PhoneNumber.Create("09120000000").Value;
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Existing_issue_signature_defaults_to_sign_in()
        => OtpChallenge.Issue(Phone, "synthetic-hash", null, null, Now).Purpose.ShouldBe(OtpPurpose.SignIn);

    [Fact]
    public void A_step_up_challenge_retains_its_purpose()
        => OtpChallenge.Issue(Phone, "synthetic-hash", null, null, Now, OtpPurpose.ShebaChange).Purpose.ShouldBe(OtpPurpose.ShebaChange);
}
