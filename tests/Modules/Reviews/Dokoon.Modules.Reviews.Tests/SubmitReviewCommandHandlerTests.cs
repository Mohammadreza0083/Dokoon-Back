using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Reviews.Application;
using Dokoon.Modules.Reviews.Application.Abstractions;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using NSubstitute;

namespace Dokoon.Modules.Reviews.Tests;

public sealed class SubmitReviewCommandHandlerTests
{
    private readonly IFoodLookup _foods = Substitute.For<IFoodLookup>();
    private readonly IReviewEligibility _eligibility = Substitute.For<IReviewEligibility>();
    private readonly IBannedTerms _terms = Substitute.For<IBannedTerms>();
    private readonly ICustomerNames _names = Substitute.For<ICustomerNames>();
    private readonly IReviewStore _store = Substitute.For<IReviewStore>();
    private readonly IReviewSettings _settings = Substitute.For<IReviewSettings>();

    [Fact]
    public async Task Ineligible_customer_never_reaches_the_review_store()
    {
        var ct = TestContext.Current.CancellationToken;
        var user = Ids.New();
        var food = Ids.New();
        _foods.RestaurantForFoodAsync(food, ct).Returns(Ids.New());
        _eligibility.CheckAsync(user, food, ct).Returns(Result.Failure(ReviewErrors.NotAllowed));

        var result = await Handler().Handle(new SubmitReviewCommand(user, food, 5, "Arrived hot"), ct);

        result.Error.Code.ShouldBe("REVIEW_NOT_ALLOWED");
        await _store.DidNotReceive().AddAsync(Arg.Any<FoodReview>(), ct);
        await _names.DidNotReceive().ReviewerNameAsync(user, ct);
    }

    [Fact]
    public async Task Trims_text_and_passes_a_flagged_snapshot_to_the_store()
    {
        var ct = TestContext.Current.CancellationToken;
        var user = Ids.New();
        var food = Ids.New();
        _foods.RestaurantForFoodAsync(food, ct).Returns(Ids.New());
        _eligibility.CheckAsync(user, food, ct).Returns(Result.Success());
        _terms.GetAsync(ct).Returns((IReadOnlyCollection<string>)["spam"]);
        _names.ReviewerNameAsync(user, ct).Returns("Sara");
        _settings.AutoApproveAsync(Arg.Any<CancellationToken>()).Returns(true);
        _store.AddAsync(Arg.Any<FoodReview>(), ct).Returns(Result.Success());

        var collector = FakeLogCollector.Create(new FakeLogCollectorOptions());
        var logger = new FakeLogger<SubmitReviewCommandHandler>(collector);
        var result = await Handler(logger).Handle(new SubmitReviewCommand(user, food, 5, " spam "), ct);
        var record = collector.GetSnapshot().ShouldHaveSingleItem();
        record.Message.ShouldNotContain("spam");
        record.Message.ShouldNotContain("Sara");

        result.IsSuccess.ShouldBeTrue();
        await _store.Received(1).AddAsync(Arg.Is<FoodReview>(review =>
            review.Text == "spam" && review.Status == ReviewStatus.Pending && review.AuthorName == "Sara"), ct);
    }

    private SubmitReviewCommandHandler Handler(ILogger<SubmitReviewCommandHandler>? logger = null)
        => new(_foods, _eligibility, _terms, _names, _store, _settings, TimeProvider.System,
            logger ?? NullLogger<SubmitReviewCommandHandler>.Instance);
}
