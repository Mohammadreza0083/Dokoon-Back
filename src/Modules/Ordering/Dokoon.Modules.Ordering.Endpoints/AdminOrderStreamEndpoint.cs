using System.Net.WebSockets;
using System.Text.Json;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Ordering.Application.Admin;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Ordering.Endpoints;

internal static class AdminOrderStreamEndpoint
{
    private const string DefaultAdminOrigin = "https://admin.loghmechiapp.ir";
    private const int MaxConnectionsPerAdmin = 3;
    private static readonly TimeSpan SnapshotInterval = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions WireJson = new(JsonSerializerDefaults.Web);

    public static async Task StreamAsync(HttpContext http, Guid? cityId, IConfiguration configuration,
        IServiceScopeFactory scopes, TimeProvider clock)
    {
        if (!SessionCookie.AuthenticatedWithCookie(http))
        {
            await CommonErrors.Unauthorized.ToProblem().ExecuteAsync(http);
            return;
        }

        var origin = http.Request.Headers.Origin.ToString();
        var adminOrigin = configuration["Cors:AdminOrigin"] ?? DefaultAdminOrigin;
        if (!string.Equals(origin, adminOrigin, StringComparison.OrdinalIgnoreCase)
            || !CorsSetup.AllowedOrigins(configuration).Contains(origin, StringComparer.OrdinalIgnoreCase))
        {
            await CommonErrors.Forbidden.ToProblem().ExecuteAsync(http);
            return;
        }

        if (!http.WebSockets.IsWebSocketRequest)
        {
            await CommonErrors.BadRequest.ToProblem().ExecuteAsync(http);
            return;
        }

        var actor = AccessClaims.UserIdOf(http.User);
        var query = new ListLiveAdminOrders(actor, cityId, AccessClaims.SessionIdOf(http.User));
        var initial = await ReadSnapshotAsync(scopes, query, http.RequestAborted);
        if (initial.IsFailure)
        {
            await initial.Error.ToProblem().ExecuteAsync(http);
            return;
        }

        using var slot = ConnectionRegistry.Instance.Acquire($"ws:admin-orders:{actor}", MaxConnectionsPerAdmin);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted, slot.Token);
        using var socket = await http.WebSockets.AcceptWebSocketAsync();
        await PumpAsync(socket, scopes, query, initial.Value, clock, lifetime);
    }

    private static async Task PumpAsync(WebSocket socket, IServiceScopeFactory scopes, ListLiveAdminOrders query,
        AdminLiveOrders initial, TimeProvider clock, CancellationTokenSource lifetime)
    {
        var ct = lifetime.Token;
        var receive = socket.ReceiveAsync(new ArraySegment<byte>(new byte[1]), ct);
        try
        {
            IReadOnlyDictionary<Guid, AdminLiveOrder> previous = new Dictionary<Guid, AdminLiveOrder>();
            previous = await SendChangesAsync(socket, initial.Items, previous, ct);
            using var timer = new PeriodicTimer(SnapshotInterval, clock);
            while (!ct.IsCancellationRequested)
            {
                var tick = timer.WaitForNextTickAsync(ct).AsTask();
                if (await Task.WhenAny(tick, receive) == receive)
                {
                    var received = await receive;
                    await CloseAsync(socket, received.MessageType == WebSocketMessageType.Close
                        ? WebSocketCloseStatus.NormalClosure : WebSocketCloseStatus.PolicyViolation);
                    return;
                }

                if (!await tick)
                {
                    return;
                }

                var next = await ReadSnapshotAsync(scopes, query, ct);
                if (next.IsFailure || next.Value.AssignedCityId != initial.AssignedCityId)
                {
                    await CloseAsync(socket, WebSocketCloseStatus.PolicyViolation);
                    return;
                }

                previous = await SendChangesAsync(socket, next.Value.Items, previous, ct);
            }
        }
        catch (Exception error) when (IsDisconnected(error, ct))
        {
            // The client closed the socket or this connection was evicted.
        }
        finally
        {
            await lifetime.CancelAsync();
            try
            {
                await receive;
            }
            catch (Exception error) when (IsDisconnected(error, ct))
            {
                // Cancel the outstanding receive when the stream exits.
            }
        }
    }

    private static async Task<Result<AdminLiveOrders>> ReadSnapshotAsync(IServiceScopeFactory scopes,
        ListLiveAdminOrders query, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(query, ct);
    }

    private static async Task<Dictionary<Guid, AdminLiveOrder>> SendChangesAsync(WebSocket socket,
        IReadOnlyList<AdminLiveOrder> items, IReadOnlyDictionary<Guid, AdminLiveOrder> previous, CancellationToken ct)
    {
        var current = items.ToDictionary(order => order.Id);
        foreach (var id in previous.Keys)
        {
            if (!current.ContainsKey(id))
            {
                await SendAsync(socket, new { type = "removed", id }, ct);
            }
        }

        foreach (var order in items)
        {
            if (!previous.TryGetValue(order.Id, out var last) || last != order)
            {
                await SendAsync(socket, new { type = "order", order }, ct);
            }
        }

        return current;
    }

    private static Task SendAsync<T>(WebSocket socket, T value, CancellationToken ct)
        => socket.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(value, WireJson)),
            WebSocketMessageType.Text, endOfMessage: true, ct);

    private static async Task CloseAsync(WebSocket socket, WebSocketCloseStatus status)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            await socket.CloseOutputAsync(status, null, timeout.Token);
        }
        catch (Exception error) when (IsDisconnected(error, timeout.Token))
        {
            // The peer is already gone.
        }
    }

    private static bool IsDisconnected(Exception error, CancellationToken ct)
        => error is WebSocketException or IOException || error is OperationCanceledException && ct.IsCancellationRequested;
}
