using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Dispatch.Infrastructure;

namespace Dokoon.Modules.Dispatch.Tests.Jobs;

public sealed class OfferEconomicsTests
{
    [Theory]
    [InlineData(1, 3d)]
    [InlineData(2, 5d)]
    [InlineData(3, 7d)]
    [InlineData(4, 8d)]
    [InlineData(9, 8d)]
    public void RadiusForWave_grows_to_the_configured_cap(int wave, double expectedKm)
        => OfferEconomics.RadiusForWave(wave, new DispatchOptions()).ShouldBe(expectedKm);

    [Fact]
    public void Minutes_rounds_the_combined_distance_up()
        => OfferEconomics.Minutes(1.2, 3.4).ShouldBe(15);
}
