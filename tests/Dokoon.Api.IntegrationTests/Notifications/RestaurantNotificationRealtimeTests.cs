using System.Net.WebSockets;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;

namespace Dokoon.Api.IntegrationTests.Notifications;

public sealed class RestaurantNotificationRealtimeTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task A_new_order_publishes_the_restaurant_notification_frame()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var ticketResponse = await data.Manager.PostAsync("/v1/r/stream/ticket", null, ct);
        ticketResponse.EnsureSuccessStatusCode();
        var ticket = (await OrderingTestData.JsonAsync(ticketResponse, ct)).GetProperty("ticket").GetString()!;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        using var socket = await fx.Api.Server.CreateWebSocketClient().ConnectAsync(
            new Uri("wss://localhost/v1/r/stream?ticket=" + Uri.EscapeDataString(ticket)), deadline.Token);
        using var order = await OrderingTestData.PlaceAsync(data.Customer, data.Draft(), ct);
        order.EnsureSuccessStatusCode();
        deadline.CancelAfter(TimeSpan.FromSeconds(5));

        var observedOrder = false;
        var observedNotification = false;
        while (!observedOrder || !observedNotification)
        {
            using var buffer = new MemoryStream();
            var bytes = new byte[4096];
            ValueWebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(bytes.AsMemory(), deadline.Token);
                result.MessageType.ShouldBe(WebSocketMessageType.Text);
                buffer.Write(bytes, 0, result.Count);
            } while (!result.EndOfMessage);

            buffer.Position = 0;
            using var frame = await JsonDocument.ParseAsync(buffer, cancellationToken: deadline.Token);
            var kind = frame.RootElement.GetProperty("event").GetString();
            observedOrder |= kind == "order.created";
            if (kind == "notification.created")
            {
                frame.RootElement.GetProperty("data").GetProperty("unread").GetBoolean().ShouldBeTrue();
                observedNotification = true;
            }
        }
    }
}
