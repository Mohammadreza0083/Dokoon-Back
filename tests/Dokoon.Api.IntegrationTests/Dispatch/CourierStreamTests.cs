using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;

namespace Dokoon.Api.IntegrationTests.Dispatch;

public sealed class CourierStreamTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly DispatchOfferTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_courier_ticket_upgrades_and_receives_offer_created()
    {
        using var order = await _data.PrepareAsync();
        using var courier = await _data.OnlineCourierAsync(order);
        var ticket = await TicketAsync(courier.Client);
        using var socket = await ConnectAsync(ticket, "https://courier.loghmechiapp.ir");

        await DispatchOfferTestData.ReadyAsync(order);

        var frame = await ReadFrameAsync(socket);
        frame.GetProperty("event").GetString().ShouldBe("offer.created");
        var offer = frame.GetProperty("data");
        var listed = await DispatchOfferTestData.WaitForOfferAsync(courier.Client);
        offer.GetProperty("id").GetGuid().ShouldBe(listed.GetProperty("id").GetGuid());
        OfferEndpointTests.AssertNoCustomerDetails(offer);
    }

    [Fact]
    public async Task Another_courier_accepting_revokes_the_connected_couriers_offer_as_taken()
    {
        using var order = await _data.PrepareAsync();
        using var listener = await _data.OnlineCourierAsync(order);
        using var winner = await _data.OnlineCourierAsync(order);
        using var socket = await ConnectAsync(await TicketAsync(listener.Client));
        await DispatchOfferTestData.ReadyAsync(order);
        var created = await ReadFrameAsync(socket);
        created.GetProperty("event").GetString().ShouldBe("offer.created");
        var revokedId = created.GetProperty("data").GetProperty("id").GetGuid();
        var winningOffer = await DispatchOfferTestData.WaitForOfferAsync(winner.Client);

        using var accepted = await DispatchOfferTestData.AcceptAsync(winner.Client, winningOffer.GetProperty("id").GetGuid());
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);

        var revoked = await ReadFrameAsync(socket);
        revoked.GetProperty("event").GetString().ShouldBe("offer.revoked");
        revoked.GetProperty("data").GetProperty("offerId").GetGuid().ShouldBe(revokedId);
        revoked.GetProperty("data").GetProperty("reason").GetString().ShouldBe("taken");
    }

    [Fact]
    public async Task The_courier_session_issues_a_ticket_and_the_ticket_is_consumed_once()
    {
        using var order = await _data.PlaceAsync();
        using var courier = await _data.OnlineCourierAsync(order);
        using var withoutTicket = await courier.Client.GetAsync("/v1/c/stream", Ct);
        withoutTicket.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var ticket = await TicketAsync(courier.Client);
        using var socket = await ConnectAsync(ticket);
        socket.State.ShouldBe(WebSocketState.Open);

        await AssertUpgradeRejectedAsync(ticket, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_restaurant_ticket_cannot_upgrade_on_the_courier_stream()
    {
        using var order = await _data.PlaceAsync();
        using var response = await order.Checkout.Manager.PostAsync("/v1/r/stream/ticket", null, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var ticket = (await OrderingTestData.JsonAsync(response, Ct)).GetProperty("ticket").GetString();
        ticket.ShouldNotBeNullOrEmpty();

        await AssertUpgradeRejectedAsync(ticket, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task An_origin_outside_the_allow_list_gets_403()
    {
        using var order = await _data.PlaceAsync();
        using var courier = await _data.OnlineCourierAsync(order);
        var ticket = await TicketAsync(courier.Client);

        await AssertUpgradeRejectedAsync(ticket, HttpStatusCode.Forbidden, "https://outside.example");
    }

    private static async Task<string> TicketAsync(HttpClient client)
    {
        using var response = await client.PostAsync("/v1/c/stream/ticket", null, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await OrderingTestData.JsonAsync(response, Ct);
        var ticket = body.GetProperty("ticket").GetString();
        ticket.ShouldNotBeNullOrEmpty();
        body.GetProperty("expiresAt").TryGetDateTimeOffset(out _).ShouldBeTrue();
        return ticket;
    }

    private async Task AssertUpgradeRejectedAsync(string ticket, HttpStatusCode expected, string? origin = null)
    {
        int? status = null;
        await Should.ThrowAsync<InvalidOperationException>(async () =>
        {
            using var socket = await ConnectAsync(ticket, origin, code => status = code);
        });
        status.ShouldBe((int)expected);
    }

    private async Task<WebSocket> ConnectAsync(string ticket, string? origin = null, Action<int>? captureStatus = null)
    {
        var client = fx.Api.Server.CreateWebSocketClient();
        client.ConfigureRequest = request =>
        {
            if (origin is not null)
                request.Headers.Origin = origin;
            if (captureStatus is not null)
            {
                var response = request.HttpContext.Response;
                response.OnStarting(() =>
                {
                    captureStatus(response.StatusCode);
                    return Task.CompletedTask;
                });
            }
        };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        return await client.ConnectAsync(new Uri($"wss://localhost/v1/c/stream?ticket={Uri.EscapeDataString(ticket)}"), deadline.Token);
    }

    private static async Task<JsonElement> ReadFrameAsync(WebSocket socket)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        using var frame = new MemoryStream();
        var buffer = new byte[4096];
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), deadline.Token);
            result.MessageType.ShouldBe(WebSocketMessageType.Text);
            frame.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);

        frame.Position = 0;
        using var json = await JsonDocument.ParseAsync(frame, cancellationToken: deadline.Token);
        return json.RootElement.Clone();
    }
}
