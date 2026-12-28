using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class RestaurantStreamTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly OrderingTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task New_order_reaches_the_managers_websocket(bool separateApiInstance)
    {
        var data = await _data.CheckoutAsync(Ct);
        await using var second = separateApiInstance ? fx.CreateSiblingApi() : null;
        var receiver = second ?? fx.Api;
        if (second is not null)
        {
            second.Services.GetServices<IHostedService>().OfType<OutboxDispatcher<OrderingDbContext>>().ShouldBeEmpty();
            // Finish the receiver's first Redis subscription before starting the ticket clock.
            var bus = second.Services.GetRequiredService<IRealtimeBus>();
            await using var warmup = await bus.SubscribeAsync(RealtimeChannels.Restaurant(Ids.New()), Ct);
        }

        var ticket = await TicketAsync(data.Manager);
        ticket.ExpiresInSec.ShouldBe(30);
        using var socket = await ConnectAsync(receiver, ticket.Value);

        using var placed = await OrderingTestData.PlaceAsync(data.Customer, data.Draft(), Ct);
        placed.StatusCode.ShouldBe(HttpStatusCode.Created);
        var orderId = (await OrderingTestData.JsonAsync(placed, Ct)).GetProperty("order").GetProperty("id").GetGuid();
        var frame = await ReadFrameAsync(socket, TimeSpan.FromSeconds(15));

        frame.GetProperty("event").GetString().ShouldBe("order.created");
        var order = frame.GetProperty("data");
        order.GetProperty("id").GetGuid().ShouldBe(orderId);
        order.GetProperty("status").GetString().ShouldBe("new");
        order.GetProperty("customerPhoneMasked").GetString().ShouldBe("0912***4567");
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    [InlineData(true, HttpStatusCode.Forbidden)]
    public async Task Ticket_requires_a_restaurant_session(bool signIn, HttpStatusCode status)
    {
        using var client = signIn ? await fx.SignedInAsync() : fx.Api.Client();
        using var response = await client.PostAsync("/v1/r/stream/ticket", null, Ct);
        response.StatusCode.ShouldBe(status);
    }

    [Fact]
    public async Task A_ticket_can_only_upgrade_once()
    {
        var data = await _data.CheckoutAsync(Ct);
        var ticket = await TicketAsync(data.Manager);
        using var first = await ConnectAsync(fx.Api, ticket.Value);

        await AssertUpgradeRejectedAsync(fx.Api, ticket.Value, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Expired_ticket_returns_401()
    {
        var data = await _data.CheckoutAsync(Ct);
        await using var shortTtl = fx.CreateSiblingApi("2");
        using var manager = shortTtl.Client();
        manager.DefaultRequestHeaders.Authorization = data.Manager.DefaultRequestHeaders.Authorization;
        var ticket = await TicketAsync(manager);
        ticket.ExpiresInSec.ShouldBe(2);
        await Task.Delay(TimeSpan.FromMilliseconds(2250), Ct);

        await AssertUpgradeRejectedAsync(shortTtl, ticket.Value, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Websocket_accepts_an_origin_on_the_allow_list()
    {
        var data = await _data.CheckoutAsync(Ct);
        var ticket = await TicketAsync(data.Manager);

        using var socket = await ConnectAsync(fx.Api, ticket.Value, "https://panel.loghmechiapp.ir");

        socket.State.ShouldBe(WebSocketState.Open);
    }

    [Fact]
    public async Task Websocket_rejects_an_origin_outside_the_allow_list()
    {
        var data = await _data.CheckoutAsync(Ct);
        var ticket = await TicketAsync(data.Manager);

        await AssertUpgradeRejectedAsync(fx.Api, ticket.Value, HttpStatusCode.Forbidden, "https://outside.example");
    }

    [Fact]
    public async Task A_different_restaurant_receives_its_own_order_and_no_foreign_frame()
    {
        var data = await _data.CheckoutAsync(Ct);
        var other = await _data.CheckoutAsync(Ct);
        var ticket = await TicketAsync(other.Manager);
        using var socket = await ConnectAsync(fx.Api, ticket.Value);

        using var foreign = await OrderingTestData.PlaceAsync(data.Customer, data.Draft(), Ct);
        foreign.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var own = await OrderingTestData.PlaceAsync(other.Customer, other.Draft(), Ct);
        own.StatusCode.ShouldBe(HttpStatusCode.Created);
        var expectedId = (await OrderingTestData.JsonAsync(own, Ct)).GetProperty("order").GetProperty("id").GetGuid();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        var frames = new[]
        {
            await ReadFrameAsync(socket, deadline.Token),
            await ReadFrameAsync(socket, deadline.Token),
        };

        var order = frames.Where(frame => frame.GetProperty("event").GetString() == "order.created").ShouldHaveSingleItem();
        order.GetProperty("data").GetProperty("id").GetGuid().ShouldBe(expectedId);
        var notification = frames.Where(frame => frame.GetProperty("event").GetString() == "notification.created")
            .ShouldHaveSingleItem().GetProperty("data");

        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        var expectedNotification = await db.Notifications.SingleAsync(row =>
            row.Audience == NotificationAudience.Restaurant && row.RecipientId == other.Restaurant.Id
            && row.Kind == NotificationKinds.RestaurantNewOrder && row.TargetId == expectedId, Ct);
        notification.GetProperty("id").GetGuid().ShouldBe(expectedNotification.Id);
        notification.GetProperty("title").GetString().ShouldBe(expectedNotification.Title);
        notification.GetProperty("text").GetString().ShouldBe(expectedNotification.Body);
        notification.GetProperty("createdAt").GetDateTimeOffset().ShouldBe(expectedNotification.CreatedAt);
        notification.GetProperty("unread").GetBoolean().ShouldBeTrue();

        await Should.ThrowAsync<OperationCanceledException>(() => ReadFrameAsync(socket, TimeSpan.FromSeconds(2)));
        Ct.ThrowIfCancellationRequested();
    }

    private static async Task<(string Value, int ExpiresInSec)> TicketAsync(HttpClient manager)
    {
        using var ticket = await manager.PostAsync("/v1/r/stream/ticket", null, Ct);
        ticket.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await OrderingTestData.JsonAsync(ticket, Ct);
        var value = body.GetProperty("ticket").GetString();
        value.ShouldNotBeNullOrEmpty();
        value.ShouldMatch("^[A-Za-z0-9_-]{43}$");
        return (value, body.GetProperty("expiresInSec").GetInt32());
    }

    private static async Task AssertUpgradeRejectedAsync(WebApplicationFactory<Program> api, string ticket,
        HttpStatusCode expected, string? origin = null)
    {
        int? status = null;
        await Should.ThrowAsync<InvalidOperationException>(async () =>
        {
            using var socket = await ConnectAsync(api, ticket, origin, value => status = value);
        });
        status.ShouldBe((int)expected);
    }

    private static async Task<WebSocket> ConnectAsync(WebApplicationFactory<Program> api, string ticket,
        string? origin = null, Action<int>? captureStatus = null)
    {
        var client = api.Server.CreateWebSocketClient();
        client.ConfigureRequest = request =>
        {
            if (origin is not null) request.Headers.Origin = origin;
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
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        return await client.ConnectAsync(new Uri("wss://localhost/v1/r/stream?ticket=" + Uri.EscapeDataString(ticket)), deadline.Token);
    }

    private static async Task<JsonElement> ReadFrameAsync(WebSocket socket, TimeSpan timeout)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(timeout);
        return await ReadFrameAsync(socket, deadline.Token);
    }

    private static async Task<JsonElement> ReadFrameAsync(WebSocket socket, CancellationToken ct)
    {
        using var frame = new MemoryStream();
        var buffer = new byte[4096];
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
            result.MessageType.ShouldBe(WebSocketMessageType.Text);
            frame.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);
        frame.Position = 0;
        using var json = await JsonDocument.ParseAsync(frame, cancellationToken: ct);
        return json.RootElement.Clone();
    }
}
