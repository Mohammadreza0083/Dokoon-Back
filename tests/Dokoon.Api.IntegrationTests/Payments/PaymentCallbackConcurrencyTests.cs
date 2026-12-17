namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class PaymentCallbackConcurrencyTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly PaymentTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Five_concurrent_callbacks_verify_and_publish_payment_succeeded_once(bool reportedSuccess)
    {
        await _data.EnableAsync("zibal", 0, Ct);
        var order = await _data.PlaceZibalAsync(Ct);
        if (!reportedSuccess)
        {
            fx.GatewayHandler.Script(PaymentTestData.InquiryPath, """{"result":100,"status":2}""");
        }

        _data.ScriptVerify(order.AmountToman * 10, TimeSpan.FromMilliseconds(250));
        var path = PaymentTestData.CallbackPath(order.TrackId, reportedSuccess);
        var before = fx.GatewayHandler.Calls.Count;
        using var browser = fx.Api.Client();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = Enumerable.Range(0, 5).Select(_ => CallbackAsync()).ToArray();

        release.SetResult();
        await Task.WhenAll(requests);

        var expectedCalls = reportedSuccess
            ? new[] { PaymentTestData.VerifyPath }
            : new[] { PaymentTestData.InquiryPath, PaymentTestData.VerifyPath };
        fx.GatewayHandler.Calls.Skip(before).Select(call => call.Path).ShouldBe(expectedCalls);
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
