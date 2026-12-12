using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Ordering.Application.Realtime;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Ordering.Endpoints;

/// <summary>
/// B-36 transport: the restaurant WebSocket (ticket-authenticated) and the customer SSE stream.
/// Handlers only bind, send Application messages and pump frames; Redis lives behind the ports.
/// </summary>
internal static class OrderStreamEndpoints
{
    private const int MaxRestaurantConnections = 5;
    private const int MaxOrderConnections = 3;
    private const int MaxUserConnections = 5;
    private const int MaxIncomingBytes = 4096;
    private static readonly TimeSpan RecheckInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SsePingInterval = TimeSpan.FromSeconds(15);

    public static void Map(IEndpointRouteBuilder v1)
    {
        ArgumentNullException.ThrowIfNull(v1);
        v1.MapPost("/r/stream/ticket", IssueTicketAsync)
            .RequireAuthorization(AuthorizationPolicies.Restaurant)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("realtime")
            .WithSummary("A single-use ticket for the restaurant order stream")
            .Produces<StreamTicketInfo>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        v1.MapGet("/r/stream", StreamRestaurantAsync)
            // The upgrade carries no bearer token: the single-use ticket is the credential, so the route is
            // anonymous at runtime. It still declares its audience: every /v1/r route must.
            .RequireAuthorization(AuthorizationPolicies.Restaurant)
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.General)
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

    // ---- Restaurant WebSocket ----
    private static async Task StreamRestaurantAsync(HttpContext http, string? ticket, ISender sender,
        IOrderStreamSource streams, TimeProvider clock)
    {
        var claim = await sender.Send(new ClaimStreamTicketCommand(ticket ?? string.Empty), http.RequestAborted);
        if (claim.IsFailure)
        {
            await claim.Error.ToProblem().ExecuteAsync(http);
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

        using var slot = ConnectionRegistry.Instance.Acquire($"ws:restaurant:{claim.Value.RestaurantId}", MaxRestaurantConnections);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted, slot.Token);
        // Subscribed before the upgrade: a frame published while the handshake runs is not lost.
        var subscription = await streams.SubscribeRestaurantAsync(claim.Value.RestaurantId, linked.Token);
        try
        {
            using var socket = await http.WebSockets.AcceptWebSocketAsync();
            await PumpSocketAsync(socket, subscription, claim.Value, sender, clock, linked.Token);
        }
        finally
        {
            await subscription.DisposeAsync();
        }
    }

    private static async Task PumpSocketAsync(WebSocket socket, IOrderStreamSubscription subscription,
        StreamTicketClaim claim, ISender sender, TimeProvider clock, CancellationToken ct)
    {
        using var local = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var sendGate = new SemaphoreSlim(1, 1);
        var forward = ForwardAsync(socket, subscription.Frames, sendGate, local.Token);
        var drain = DrainAsync(socket, claim, sender, clock, local.Token);
        await Task.WhenAny(forward, drain);
        await local.CancelAsync();
        WebSocketCloseStatus status;
        try
        {
            await Task.WhenAll(forward, drain);
            status = (await drain) ?? WebSocketCloseStatus.NormalClosure;
        }
        catch (Exception error) when (error is OperationCanceledException or WebSocketException or IOException)
        {
            // A dropped client or an evicted connection is a normal end, not a fault.
            status = WebSocketCloseStatus.NormalClosure;
        }

        await CloseQuietlyAsync(socket, sendGate, status);
    }

    private static async Task ForwardAsync(WebSocket socket, IAsyncEnumerable<RealtimeFrame> frames,
        SemaphoreSlim sendGate, CancellationToken ct)
    {
        await foreach (var frame in frames.WithCancellation(ct))
        {
            var payload = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["event"] = frame.Event,
                ["data"] = frame.Data,
            });
            await sendGate.WaitAsync(ct);
            try
            {
                await socket.SendAsync(Encoding.UTF8.GetBytes(payload), WebSocketMessageType.Text, true, ct);
            }
            finally
            {
                sendGate.Release();
            }
        }
    }

    private static async Task<WebSocketCloseStatus?> DrainAsync(WebSocket socket, StreamTicketClaim claim,
        ISender sender, TimeProvider clock, CancellationToken ct)
    {
        var buffer = new byte[MaxIncomingBytes];
        var received = 0;
        var pending = socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
        var nextCheck = clock.GetUtcNow() + RecheckInterval;
        while (!ct.IsCancellationRequested)
        {
            var wait = nextCheck - clock.GetUtcNow();
            var completed = await Task.WhenAny(pending, Task.Delay(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, clock, ct));
            if (completed != pending)
            {
                var access = await sender.Send(new GetRestaurantStreamAccessQuery(claim.UserId, claim.RestaurantId), ct);
                if (access.IsFailure || !access.Value)
                {
                    return WebSocketCloseStatus.PolicyViolation;
                }

                nextCheck = clock.GetUtcNow() + RecheckInterval;
                continue;
            }

            var result = await pending;
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return WebSocketCloseStatus.NormalClosure;
            }

            received += result.Count;
            if (received > MaxIncomingBytes)
            {
                return WebSocketCloseStatus.MessageTooBig;
            }

            if (result.EndOfMessage)
            {
                received = 0;
            }

            pending = socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
        }

        return null;
    }

    /// <summary>One writer at a time: a close frame must never interleave with a send.</summary>
    private static async Task CloseQuietlyAsync(WebSocket socket, SemaphoreSlim sendGate, WebSocketCloseStatus status)
    {
        if (socket.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
        {
            return;
        }

        await sendGate.WaitAsync();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await socket.CloseOutputAsync(status, null, timeout.Token);
        }
        catch (Exception error) when (error is WebSocketException or IOException or OperationCanceledException)
        {
            // The peer is already gone.
        }
        finally
        {
            sendGate.Release();
        }
    }

    // ---- Customer SSE ----
    private static async Task StreamOrderAsync(HttpContext http, Guid id, ClaimsPrincipal user, ISender sender,
        IOrderStreamSource streams, TimeProvider clock)
    {
        var userId = AccessClaims.UserIdOf(user);
        using var orderSlot = ConnectionRegistry.Instance.Acquire($"sse:order:{id}", MaxOrderConnections);
        using var userSlot = ConnectionRegistry.Instance.Acquire($"sse:user:{userId}", MaxUserConnections);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted, orderSlot.Token, userSlot.Token);
        // Subscribed before the snapshot: a status change between the read and the stream is not lost.
        var subscription = await streams.SubscribeOrderAsync(id, linked.Token);
        try
        {
            var snapshot = await sender.Send(new GetOrderStreamSnapshotQuery(userId, id), linked.Token);
            if (snapshot.IsFailure)
            {
                await snapshot.Error.ToProblem().ExecuteAsync(http);
                return;
            }

            http.Response.ContentType = "text/event-stream";
            http.Response.Headers.CacheControl = "no-cache";
            http.Response.Headers["X-Accel-Buffering"] = "no";
            await WriteStatusAsync(http.Response, snapshot.Value, linked.Token);
            if (snapshot.Value.Terminal)
            {
                return;
            }

            using var gate = new SemaphoreSlim(1, 1);
            using var pingStop = CancellationTokenSource.CreateLinkedTokenSource(linked.Token);
            var ping = PingAsync(http.Response, gate, clock, pingStop.Token);
            try
            {
                var last = (snapshot.Value.Status, snapshot.Value.Step, snapshot.Value.EtaMin, snapshot.Value.EtaMax);
                await foreach (var frame in subscription.Frames.WithCancellation(linked.Token))
                {
                    var terminal = IsTerminal(frame.Data);
                    // The outbox may still hold the order's own history: an unchanged status is not an event.
                    if (!terminal && TryState(frame.Data, out var state) && state == last)
                    {
                        continue;
                    }

                    await gate.WaitAsync(linked.Token);
                    try
                    {
                        await http.Response.WriteAsync($"event: {frame.Event}\ndata: {frame.Data.GetRawText()}\n\n", linked.Token);
                        await http.Response.Body.FlushAsync(linked.Token);
                    }
                    finally
                    {
                        gate.Release();
                    }

                    if (TryState(frame.Data, out state))
                    {
                        last = state;
                    }

                    if (terminal)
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
        finally
        {
            await subscription.DisposeAsync();
        }
    }

    private static Task WriteStatusAsync(HttpResponse response, OrderStreamSnapshot snapshot, CancellationToken ct)
        => response.WriteAsync(
            $"event: status\ndata: {JsonSerializer.Serialize(new { status = snapshot.Status, step = snapshot.Step, etaMin = snapshot.EtaMin, etaMax = snapshot.EtaMax })}\n\n", ct);

    private static bool IsTerminal(JsonElement data)
        => data.TryGetProperty("status", out var status)
           && status.GetString() is "DELIVERED" or "REJECTED" or "EXPIRED" or "CANCELED_BY_CUSTOMER" or "PAYMENT_FAILED";

    private static bool TryState(JsonElement data, out (string Status, int Step, int EtaMin, int EtaMax) state)
    {
        state = default;
        if (!data.TryGetProperty("status", out var status) || status.GetString() is not { } name
            || !data.TryGetProperty("step", out var step) || !step.TryGetInt32(out var stepValue)
            || !data.TryGetProperty("etaMin", out var etaMin) || !etaMin.TryGetInt32(out var min)
            || !data.TryGetProperty("etaMax", out var etaMax) || !etaMax.TryGetInt32(out var max))
        {
            return false;
        }

        state = (name, stepValue, min, max);
        return true;
    }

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
        catch (Exception error) when (error is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The stream ended under the ping.
        }
    }

    private static async Task<IResult> IssueTicketAsync(ClaimsPrincipal user, ISender sender, CancellationToken ct)
        => (await sender.Send(new IssueStreamTicketCommand(AccessClaims.UserIdOf(user)), ct)).ToHttpResult(TypedResults.Ok);
}
