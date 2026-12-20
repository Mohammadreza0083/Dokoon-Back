using Dokoon.Modules.Promotions.Infrastructure;
using Dokoon.SharedKernel;
using NSubstitute;
using StackExchange.Redis;

namespace Dokoon.Api.IntegrationTests.Promotions;

public sealed class PromoQuoteStateTests
{
    [Fact]
    public async Task Redis_outage_rejects_a_promo_placement()
    {
        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase().Returns(_ => throw new RedisConnectionException(
            ConnectionFailureType.UnableToConnect, CommandFlags.None, "Unavailable", null, default));
        var state = new PromoQuoteState(redis);

        (await state.TryRememberAsync(Ids.New(), Ids.New(), "VALID", 100,
            TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await state.HasDiscountChangedAsync(Ids.New(), Ids.New(), "VALID", 100,
            TestContext.Current.CancellationToken)).ShouldBeTrue();
    }
}
