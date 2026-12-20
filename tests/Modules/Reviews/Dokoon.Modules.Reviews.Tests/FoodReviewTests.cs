using Dokoon.Modules.Reviews.Domain;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Reviews.Tests;

public sealed class FoodReviewTests
{
    [Theory]
    [InlineData(true, true, ReviewStatus.Pending)]
    [InlineData(false, true, ReviewStatus.Approved)]
    [InlineData(false, false, ReviewStatus.Pending)]
    public void Initial_status_depends_on_flags_and_settings(bool flagged, bool autoApprove, ReviewStatus expected)
    {
        var review = FoodReview.Submit(Ids.New(), Ids.New(), Ids.New(), "Sara", 5, null,
            new ReviewFlags(false, flagged, false), autoApprove, DateTimeOffset.UnixEpoch);

        review.Status.ShouldBe(expected);
        review.Flags.ShouldBe(flagged ? ["phone"] : Array.Empty<string>());
    }
}
