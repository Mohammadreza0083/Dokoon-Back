namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class PaymentCallbackConcurrencyTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly PaymentTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Five_concurrent_callbacks_verify_and_publish_payment_succeeded_once()
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        _data.ScriptVerify(order.AmountToman * 10, TimeSpan.FromMilliseconds(250));
        var path = PaymentTestData.CallbackPath(order.TrackId);
        using var browser = fx.Api.Client();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = Enumerable.Range(0, 5).Select(_ => CallbackAsync()).ToArray();

        release.SetResult();
        await Task.WhenAll(requests);

        _data.VerifyCalls.ShouldBe(1);
        (await _data.PaymentSuccessesAsync(order.Id, Ct)).ShouldHaveSingleItem();
        await PaymentTestData.EventuallyAsync(async ct =>
            (await PaymentTestData.ReadOrderAsync(order, ct)).GetProperty("status").GetString() == "PLACED",
            "The concurrently verified payment did not place the order", Ct);

        async Task CallbackAsync()
        {
            await release.Task.WaitAsync(Ct);
            using var response = await browser.GetAsync(path, Ct);
            _data.AssertRedirect(response, "ok", order.Id);
        }
    }
}
