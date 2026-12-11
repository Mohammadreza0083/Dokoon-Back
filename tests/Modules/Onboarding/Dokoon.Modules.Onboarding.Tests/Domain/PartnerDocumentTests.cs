using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Tests.Domain;

public sealed class PartnerDocumentTests
{
    [Fact]
    public void Renewal_retains_the_row_and_resets_review_and_expiry()
    {
        var now = new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
        var document = PartnerDocument.Submit(Ids.New(), DocumentOwner.Courier, Ids.New(), Ids.New(), now);
        var id = document.Id;
        document.Approve(DateOnly.FromDateTime(now.AddYears(1).UtcDateTime));
        var replacement = Ids.New();

        document.Resubmit(replacement, now.AddDays(1));

        document.Id.ShouldBe(id);
        document.UploadId.ShouldBe(replacement);
        document.Status.ShouldBe(PartnerDocumentStatus.Waiting);
        document.ExpiresAt.ShouldBeNull();
    }
}
