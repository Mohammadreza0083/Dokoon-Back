using Dokoon.Modules.Promotions.Infrastructure;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Promotions;

public sealed class FailedLookupCounterTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Concurrent_lookups_can_only_take_the_configured_slots_and_a_valid_code_returns_one()
    {
        var ct = TestContext.Current.CancellationToken;
        var counter = fx.Api.Services.GetRequiredService<FailedLookupCounter>();
        var customer = Ids.New();

        var attempts = await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => counter.TryAcquireAsync(customer, ct)));
        var admitted = attempts.OfType<string>().ToArray();
        admitted.Length.ShouldBe(10);
        (await counter.TryAcquireAsync(customer, ct)).ShouldBeNull();

        (await counter.ReturnAsync(customer, admitted[0], ct)).ShouldBeTrue();
        (await counter.TryAcquireAsync(customer, ct)).ShouldNotBeNull();
        (await counter.TryAcquireAsync(customer, ct)).ShouldBeNull();
    }
}
