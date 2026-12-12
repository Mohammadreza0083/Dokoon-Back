using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Ordering.Infrastructure.Realtime;

/// <summary>B-36: the restaurant WebSocket and the customer SSE stream, both fed by the Redis bus.</summary>
public static class OrderStreamEndpoints
{
    private const int MaxRestaurantConnections = 5;
    private const int MaxOrderConnections = 3;
    private const int MaxUserConnections = 5;
    private const int MaxIncomingBytes = 4096;
    private static readonly TimeSpan RecheckInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SsePingInterval = TimeSpan.FromSeconds(15);

    internal sealed record StreamTicketResponse(string Ticket, int ExpiresInSec);

    public static void Map(IEndpointRouteBuilder v1)
    {
        ArgumentNullException.ThrowIfNull(v1);
        v1.MapPost("/r/stream/ticket", IssueTicketAsync)
            .RequireAuthorization(AuthorizationPolicies.Restaurant)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("realtime")
            .WithSummary("A single-use ticket for the restaurant order stream")
            .Produces<StreamTicketResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        v1.MapGet("/r/stream", StreamRestaurantAsync)
            // The upgrade carries no bearer token: the single-use ticket is the credential, so the route is
            // anonymous at runtime. It still declares its audience: every /v1/r route must.
            .RequireAuthorization(AuthorizationPolicies.Restaurant)
            .AllowAnonymous()
            .WithTags("realtime")
            .WithSummary("WebSocket of restaurant order events")
            .WithDescription("Authenticate with the ticket from POST /v1/r/stream/ticket. After connecting, call GET /v1/r/orders once: events before the connection are lost.");

        v1.MapGet("/orders/{id:guid}/events", StreamOrderAsync)
            .RequireAuthorization(AuthorizationPolicies.Customer)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("realtime")
            .WithSummary("Server-Sent Events of one order's status")
            .WithDescription("First event is the current status; the stream closes after a terminal status. Fallback: poll GET /v1/orders/{id} every 15 s.")
            .Produces(StatusCodes.Status200OK, contentType: "text/event-stream")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> IssueTicketAsync(ClaimsPrincipal user, IRestaurantCatalog catalog,
        StreamTicketStore tickets, IOptions<OrderStreamOptions> options, CancellationToken ct)
    {
        var userId = AccessClaims.UserIdOf(user);
        var restaurantId = await catalog.RestaurantOfManagerAsync(userId, ct);
        if (restaurantId is null)
        {
            return CommonErrors.Forbidden.ToProblem();
        }

        var ttl = TimeSpan.FromSeconds(options.Value.StreamTicketTtlSeconds);
        var ticket = await tickets.IssueAsync(userId, restaurantId.Value, ttl, ct);
        return Results.Ok(new StreamTicketResponse(ticket, (int)ttl.TotalSeconds));
    }

    private static async Task StreamRestaurantAsync(HttpContext http, string? ticket, StreamTicketStore tickets,
        IRealtimeBus bus, IRestaurantCatalog catalog, TimeProvider clock)
    {
        var claimed = await tickets.ClaimAsync(ticket, http.RequestAborted);
        if (claimed is null)
        {
            await CommonErrors.Unauthorized.ToProblem().ExecuteAsync(http);
            return;
        }

        // Browsers send Origin on the upgrade; without the check any site could ride a stolen ticket.
        var origin = http.Request.Headers.Origin.ToString();
        var configuration = http.RequestServices.GetRequiredService<IConfiguration>();
        if (origin.Length > 0 && !CorsSetup.AllowedOrigins(configuration).Contains(origin, StringComparer.OrdinalIgnoreCase))
        {
            await CommonErrors.Forbidden.ToProblem().ExecuteAsync(http);
            return;
        }

        if (!http.WebSockets.IsWebSocketRequest)
        {
            await CommonErrors.BadRequest.ToProblem().ExecuteAsync(http);
            return;
        }

        using var slot = ConnectionRegistry.Instance.Acquire($"ws:restaurant:{claimed.RestaurantId}", MaxRestaurantConnections);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted, slot.Token);
        using var socket = await http.WebSockets.AcceptWebSocketAsync();
        await RunSocketAsync(socket, bus.Subscribe(RealtimeChannels.Restaurant(claimed.RestaurantId), linked.Token),
            claimed, catalog, clock, linked.Token);
    }

    private static async Task RunSocketAsync(WebSocket socket, IAsyncEnumerable<RealtimeEvent> events, StreamTicket ticket,
        IRestaurantCatalog catalog, TimeProvider clock, CancellationToken ct)
    {
        using var local = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var forward = ForwardAsync(socket, events, local.Token);
        var drain = DrainAsync(socket, ticket, catalog, clock, local.Token);
        await Task.WhenAny(forward, drain);
        await local.CancelAsync();
        try
        {
            await Task.WhenAll(forward, drain);
        }
        catch (OperationCanceledException)
        {
            // The other direction was stopped on purpose.
        }
    }

    private static async Task ForwardAsync(WebSocket socket, IAsyncEnumerable<RealtimeEvent> events, CancellationToken ct)
    {
        await foreach (var message in events.WithCancellation(ct))
        {
            var frame = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["event"] = message.Event,
                ["data"] = message.Data,
            });
            await socket.SendAsync(Encoding.UTF8.GetBytes(frame), WebSocketMessageType.Text, true, ct);
        }
    }

    private static async Task DrainAsync(WebSocket socket, StreamTicket ticket, IRestaurantCatalog catalog,
        TimeProvider clock, CancellationToken ct)
    {
        var buffer = new byte[MaxIncomingBytes];
        var received = 0;
        var pending = socket.ReceiveAsync(buffer, ct);
        var nextCheck = clock.GetUtcNow() + RecheckInterval;
        while (!ct.IsCancellationRequested)
        {
            var wait = nextCheck - clock.GetUtcNow();
            var completed = await Task.WhenAny(pending, Task.Delay(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, clock, ct));
            if (completed != pending)
            {
                if (!await StillAllowedAsync(ticket, catalog, ct))
                {
                    await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "session ended", CancellationToken.None);
                    return;
                }

                nextCheck = clock.GetUtcNow() + RecheckInterval;
                continue;
            }

            var result = await pending;
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return;
            }

            received += result.Count;
            if (received > MaxIncomingBytes)
            {
                await socket.CloseAsync(WebSocketCloseStatus.MessageTooBig, "too large", CancellationToken.None);
                return;
            }

            if (result.EndOfMessage)
            {
                received = 0;
            }

            pending = socket.ReceiveAsync(buffer, ct);
        }
    }

    private static async Task<bool> StillAllowedAsync(StreamTicket ticket, IRestaurantCatalog catalog, CancellationToken ct)
        => await catalog.RestaurantOfManagerAsync(ticket.UserId, ct) == ticket.RestaurantId
           && await catalog.IsVisibleAsync(ticket.RestaurantId, ct);

    private static async Task StreamOrderAsync(HttpContext http, Guid id, ClaimsPrincipal user, OrderingDbContext db,
        IRealtimeBus bus, TimeProvider clock)
    {
        var userId = AccessClaims.UserIdOf(user);
        var order = await db.Orders.AsNoTracking()
            .SingleOrDefaultAsync(value => value.Id == id && value.CustomerUserId == userId, http.RequestAborted);
        if (order is null)
        {
            await CommonErrors.NotFound.ToProblem().ExecuteAsync(http);
            return;
        }

        http.Response.ContentType = "text/event-stream";
        http.Response.Headers.CacheControl = "no-cache";
        http.Response.Headers["X-Accel-Buffering"] = "no";
        await WriteStatusAsync(http.Response, order.Status.ToContract(), order.Step, order.EtaMin, order.EtaMax,
            http.RequestAborted);
        if (order.Status.IsTerminal())
        {
            return;
        }

        using var orderSlot = ConnectionRegistry.Instance.Acquire($"sse:order:{id}", MaxOrderConnections);
        using var userSlot = ConnectionRegistry.Instance.Acquire($"sse:user:{userId}", MaxUserConnections);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted, orderSlot.Token, userSlot.Token);
        using var gate = new SemaphoreSlim(1, 1);
        using var pingStop = CancellationTokenSource.CreateLinkedTokenSource(linked.Token);
        var ping = PingAsync(http.Response, gate, clock, pingStop.Token);
        try
        {
            await foreach (var message in bus.Subscribe(RealtimeChannels.Order(id), linked.Token))
            {
                await gate.WaitAsync(linked.Token);
                try
                {
                    await http.Response.WriteAsync($"event: {message.Event}\ndata: {message.Data.GetRawText()}\n\n", linked.Token);
                    await http.Response.Body.FlushAsync(linked.Token);
                }
                finally
                {
                    gate.Release();
                }

                if (IsTerminal(message.Data))
                {
                    return;
                }
            }
        }
        finally
        {
            await pingStop.CancelAsync();
            await ping;
        }
    }

    private static Task WriteStatusAsync(HttpResponse response, string status, int step, int etaMin, int etaMax,
        CancellationToken ct)
        => response.WriteAsync(
            $"event: status\ndata: {JsonSerializer.Serialize(new { status, step, etaMin, etaMax })}\n\n", ct);

    private static bool IsTerminal(JsonElement data)
        => data.TryGetProperty("status", out var status)
           && status.GetString() is "DELIVERED" or "REJECTED" or "EXPIRED" or "CANCELED_BY_CUSTOMER" or "PAYMENT_FAILED";

    private static async Task PingAsync(HttpResponse response, SemaphoreSlim gate, TimeProvider clock, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(SsePingInterval, clock);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                await gate.WaitAsync(ct);
                try
                {
                    await response.WriteAsync(": ping\n\n", ct);
                    await response.Body.FlushAsync(ct);
                }
                finally
                {
                    gate.Release();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The stream ended.
        }
    }
}
