using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Ordering.Domain.Orders;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class OrderEventsSseTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly OrderingTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Events_send_current_status_then_the_accepted_status_with_updated_eta()
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Placed, TimeProvider.System.GetUtcNow(), Ct);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await ConnectAsync(data.Customer, order.Id, deadline.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("text/event-stream");
        response.Headers.CacheControl!.NoCache.ShouldBeTrue();
        response.Headers.GetValues("X-Accel-Buffering").ShouldBe(["no"]);
        using var stream = new StreamReader(await response.Content.ReadAsStreamAsync(deadline.Token));
        var first = await StatusAsync(stream, deadline.Token);
        first.GetProperty("status").GetString().ShouldBe("PLACED");
        first.GetProperty("step").GetInt32().ShouldBe(0);

        using var accept = await data.Manager.PostAsJsonAsync($"/v1/r/orders/{order.Id}/accept", new { prepMinutes = 35 }, deadline.Token);
        accept.StatusCode.ShouldBe(HttpStatusCode.OK);
        var updated = await StatusAsync(stream, deadline.Token);
        updated.GetProperty("status").GetString().ShouldBe("PREPARING");
        updated.GetProperty("step").GetInt32().ShouldBe(2);
        updated.GetProperty("etaMin").GetInt32().ShouldBe(40);
        updated.GetProperty("etaMax").GetInt32().ShouldBe(50);
    }

    [Fact]
    public async Task A_terminal_status_is_sent_before_the_connection_closes()
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Placed, TimeProvider.System.GetUtcNow(), Ct);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await ConnectAsync(data.Customer, order.Id, deadline.Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var stream = new StreamReader(await response.Content.ReadAsStreamAsync(deadline.Token));
        (await StatusAsync(stream, deadline.Token)).GetProperty("status").GetString().ShouldBe("PLACED");

        using var cancel = await data.Customer.PostAsJsonAsync($"/v1/orders/{order.Id}/cancel", new { reasonId = "mistake" }, deadline.Token);
        cancel.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await StatusAsync(stream, deadline.Token)).GetProperty("status").GetString().ShouldBe("CANCELED_BY_CUSTOMER");
        (await stream.ReadLineAsync(deadline.Token)).ShouldBeNull();
    }

    [Fact]
    public async Task Order_event_stream_is_visible_only_to_its_customer()
    {
        var data = await _data.CheckoutAsync(Ct);
        var order = await PersistedOrderTestData.SeedAsync(fx, data, OrderStatus.Delivered, TimeProvider.System.GetUtcNow(), Ct);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        using var owner = await ConnectAsync(data.Customer, order.Id, deadline.Token);
        owner.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var other = await fx.SignedInAsync();
        using var response = await ConnectAsync(other, order.Id, deadline.Token);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static Task<HttpResponseMessage> ConnectAsync(HttpClient client, Guid orderId, CancellationToken ct)
        => client.GetAsync($"/v1/orders/{orderId}/events", HttpCompletionOption.ResponseHeadersRead, ct);

    private static async Task<JsonElement> StatusAsync(StreamReader reader, CancellationToken ct)
    {
        string? eventName = null;
        var data = new List<string>();
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (line.Length == 0)
            {
                if (eventName == "status" && data.Count != 0)
                {
                    using var json = JsonDocument.Parse(string.Join('\n', data));
                    return json.RootElement.Clone();
                }

                data.Clear();
                eventName = null;
                continue;
            }

            if (line[0] == ':') continue;
            var separator = line.IndexOf(':');
            var field = separator < 0 ? line : line[..separator];
            var value = separator < 0 ? "" : line[(separator + 1)..];
            if (value.StartsWith(' ')) value = value[1..];
            if (field == "event") eventName = value;
            if (field == "data") data.Add(value);
        }
        throw new InvalidOperationException("The stream ended without a status event.");
    }
}
