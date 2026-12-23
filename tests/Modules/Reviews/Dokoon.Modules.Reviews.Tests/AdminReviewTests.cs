using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Reviews.Application;
using Dokoon.SharedKernel;
using NSubstitute;

namespace Dokoon.Modules.Reviews.Tests;

public sealed class AdminReviewTests
{
    [Theory]
    [InlineData("approve", true)]
    [InlineData("remove", true)]
    [InlineData("reject", true)]
    [InlineData("publish", false)]
    public void Only_known_decisions_are_accepted(string decision, bool expected)
    {
        new DecideReviewValidator().Validate(new DecideReview(Ids.New(), Ids.New(), decision, "Reason")).IsValid.ShouldBe(expected);
    }

    [Fact]
    public async Task Missing_scope_denies_review_queue()
    {
        var scope = Substitute.For<IAdminCityScope>();
        var store = Substitute.For<IAdminReviews>();
        var result = await new ReviewQueueQueryHandler(scope, store).Handle(new(Ids.New(), null, 20, null), TestContext.Current.CancellationToken);
        result.Error.ShouldBe(CommonErrors.Forbidden);
        store.ReceivedCalls().ShouldBeEmpty();
    }
}
