using Dokoon.Modules.Reviews.Domain;

namespace Dokoon.Modules.Reviews.Tests;

public sealed class FoodReviewStatsTests
{
    [Fact]
    public void Counts_approved_stars_in_descending_order_and_can_reverse_a_rating()
    {
        var stats = new FoodReviewStats();
        stats.Apply(5, 1);
        stats.Apply(4, 1);
        stats.Apply(4, 1);
        stats.Average.ShouldBe(4.3);
        stats.Count.ShouldBe(3);
        stats.Distribution.ShouldBe([1, 2, 0, 0, 0]);

        stats.Apply(4, -1);
        stats.Average.ShouldBe(4.5);
        stats.Distribution.ShouldBe([1, 1, 0, 0, 0]);
    }
}
