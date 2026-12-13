using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.SharedKernel;
using Npgsql;

namespace Dokoon.Api.IntegrationTests.Dispatch;

public sealed class DeliverEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly ActiveDeliveryTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Cash_delivery_records_52000_and_updates_the_customer_order()
    {
        using var assigned = await AtHandoverAsync();

        using var response = await assigned.Courier.PostAsJsonAsync(
            assigned.Path("deliver"), new { cashCollected = 52_000L }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await OrderingTestData.JsonAsync(response, Ct);
        body.GetProperty("earn").GetInt64().ShouldBe(assigned.OfferEarn);
        body.GetProperty("cashMismatch").GetBoolean().ShouldBeFalse();
        var customer = await ActiveDeliveryTestData.WaitForCustomerOrderAsync(assigned, order => order.GetProperty("status").GetString() == "DELIVERED",
            "Customer order did not reach DELIVERED", Ct);
        customer.GetProperty("paymentStatus").GetString().ShouldBe("cash_collected");

        var completed = await ReadCompletionEventAsync(assigned.OrderId);
        completed.GetProperty("CashCollectedToman").GetInt64().ShouldBe(52_000L);
    }

    [Fact]
    public async Task Cash_delivery_without_an_amount_returns_CASH_REQUIRED()
    {
        using var assigned = await AtHandoverAsync();

        using var response = await assigned.Courier.PostAsJsonAsync(assigned.Path("deliver"), new { }, Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.UnprocessableEntity, "CASH_REQUIRED", Ct);
    }

    [Fact]
    public async Task Deliver_replays_the_same_body_for_the_same_idempotency_key()
    {
        using var assigned = await AtHandoverAsync();
        var key = Ids.New().ToString();

        using var first = await SendDeliverAsync();
        using var second = await SendDeliverAsync();

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.Headers.GetValues("Idempotent-Replayed").ShouldBe(["true"]);
        (await second.Content.ReadAsStringAsync(Ct)).ShouldBe(await first.Content.ReadAsStringAsync(Ct));

        async Task<HttpResponseMessage> SendDeliverAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, assigned.Path("deliver"))
            {
                Content = JsonContent.Create(new { cashCollected = 52_000L }),
            };
            request.Headers.Add("Idempotency-Key", key);
            return await assigned.Courier.SendAsync(request, Ct);
        }
    }

    [Fact]
    public async Task After_delivery_the_active_order_is_gone_and_the_courier_can_go_offline()
    {
        using var assigned = await AtHandoverAsync();
        using var delivered = await assigned.Courier.PostAsJsonAsync(
            assigned.Path("deliver"), new { cashCollected = 52_000L }, Ct);
        delivered.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var active = await assigned.Courier.GetAsync(ActiveDeliveryTestData.ActivePath, Ct);
        using var offline = await assigned.Courier.PutAsJsonAsync("/v1/c/status", new { online = false }, Ct);

        active.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        offline.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(offline, Ct)).GetProperty("online").GetBoolean().ShouldBeFalse();
    }

    private async Task<AssignedDelivery> AtHandoverAsync()
    {
        var assigned = await _data.AssignAsync(Ct);
        try
        {
            await ActiveDeliveryTestData.AdvanceAsync(assigned, "pickup", Ct);
            await ActiveDeliveryTestData.AdvanceAsync(assigned, "toCust", Ct, assigned.LineIds);
            await ActiveDeliveryTestData.AdvanceAsync(assigned, "handover", Ct);
            return assigned;
        }
        catch
        {
            assigned.Dispose();
            throw;
        }
    }

    private async Task<JsonElement> ReadCompletionEventAsync(Guid orderId)
    {
        await using var connection = new NpgsqlConnection(fx.AppConnection);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT payload::text
            FROM dispatch.outbox_messages
            WHERE starts_with(type, 'Dokoon.Modules.Dispatch.Contracts.DeliveryCompleted,')
              AND payload ->> 'OrderId' = @orderId
            """, connection);
        command.Parameters.AddWithValue("orderId", orderId.ToString());
        await using var rows = await command.ExecuteReaderAsync(Ct);
        (await rows.ReadAsync(Ct)).ShouldBeTrue("Expected a DeliveryCompleted outbox row for the delivered order.");
        using var json = JsonDocument.Parse(rows.GetString(0));
        (await rows.ReadAsync(Ct)).ShouldBeFalse("Expected one DeliveryCompleted outbox row for the delivered order.");
        return json.RootElement.Clone();
    }
}
