using Dokoon.Modules.Dispatch.Infrastructure;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Onboarding.Contracts;

namespace Dokoon.Modules.Dispatch.Tests.Jobs;

public sealed class CourierEarningPolicyTests
{
    [Theory]
    [InlineData(null, 12)]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    public async Task Fleet_override_precedes_global_rate(int? rate, int expected)
    {
        var courier = Ids.New();
        var finance = Substitute.For<IGlobalFinancePolicy>();
        finance.ReadAsync(Arg.Any<CancellationToken>()).Returns(new GlobalFinancePolicy(10, null, 80, null, [], 12));
        var directory = Substitute.For<ICourierDirectory>();
        directory.CardAsync(courier, Arg.Any<CancellationToken>()).Returns(new CourierCard("Test", "car", Ids.New(), rate));
        var policy = new DefaultEarningPolicy(finance, directory);
        (await policy.RateForAsync(courier, CancellationToken.None)).ShouldBe((decimal)expected);
    }
    [Fact]
    public void Rescued_job_offers_the_full_courier_fee_less_commission()
    {
        var job = Dokoon.Modules.Dispatch.Domain.Jobs.DeliveryJob.Open(Ids.New(), true, 550000, 70000,
            TimeProvider.System.GetUtcNow(), 70000);
        job.OfferEarning(10m).ShouldBe(63000);
        job.DueToman.ShouldBe(550000);
    }
}
