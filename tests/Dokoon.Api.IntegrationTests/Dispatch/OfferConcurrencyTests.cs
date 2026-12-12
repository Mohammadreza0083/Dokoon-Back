using System.Net;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Dispatch.Contracts;

namespace Dokoon.Api.IntegrationTests.Dispatch;

public sealed class OfferConcurrencyTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly DispatchOfferTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Five_simultaneous_accepts_assign_one_courier_and_emit_one_CourierAssigned()
    {
        using var order = await _data.PrepareAsync();
        var couriers = new List<DispatchOfferTestData.CourierSession>();
        try
        {
            for (var index = 0; index < 5; index++)
                couriers.Add(await _data.OnlineCourierAsync(order));

            await DispatchOfferTestData.ReadyAsync(order);
            var offers = await Task.WhenAll(couriers.Select(courier => DispatchOfferTestData.WaitForOfferAsync(courier.Client)));
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var accepts = couriers.Zip(offers, (courier, offer) => AcceptWhenReleasedAsync(courier, offer.GetProperty("id").GetGuid(), start.Task))
                .ToArray();

            start.SetResult();
            var results = await Task.WhenAll(accepts);

            var winner = results.Where(result => result.Status == HttpStatusCode.OK).ShouldHaveSingleItem();
            var losers = results.Where(result => result.CourierId != winner.CourierId).ToArray();
            losers.Length.ShouldBe(4);
            foreach (var loser in losers)
            {
                loser.Status.ShouldBe(HttpStatusCode.Conflict);
                loser.Code.ShouldBe("OFFER_UNAVAILABLE");
            }

            (await _data.AssignedCourierAsync(order.Id)).ShouldBe(winner.CourierId);
            (await _data.DispatchEventCountAsync<CourierAssigned>(order.Id)).ShouldBe(1);
        }
        finally
        {
            foreach (var courier in couriers)
                courier.Dispose();
        }
    }

    private static async Task<(Guid CourierId, HttpStatusCode Status, string? Code)> AcceptWhenReleasedAsync(
        DispatchOfferTestData.CourierSession courier, Guid offerId, Task start)
    {
        await start;
        using var response = await DispatchOfferTestData.AcceptAsync(courier.Client, offerId);
        var code = response.IsSuccessStatusCode
            ? null
            : (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("code").GetString();
        return (courier.Id, response.StatusCode, code);
    }
}
