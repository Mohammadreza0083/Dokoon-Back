using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Dispatch.Application.Realtime;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Dispatch.Endpoints;

/// <summary>
/// The courier WebSocket: a single-use ticket authenticates the upgrade through its own scheme,
/// then the courier's own realtime channel feeds it offer and order frames.
/// </summary>
internal static class CourierStreamEndpoints
{
    private const int MaxCourierConnections = 5;
    private const int MaxIncomingBytes = 4096;
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Slots = new();

    public static void Map(IEndpointRouteBuilder v1)
    {
        ArgumentNullException.ThrowIfNull(v1);
        var couriers = v1.MapGroup("/c").RequireAuthorization(AuthorizationPolicies.Courier).WithTags("realtime");

        couriers.MapPost("/stream/ticket", async (ISender sender, CancellationToken ct)
                => (await sender.Send(new IssueCourierStreamTicketCommand(), ct)).ToHttpResult(TypedResults.Ok))
            .WithMetadata(new NativeClientCsrfAttribute())
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithSummary("A single-use ticket for the courier stream")
            .Produces<CourierStreamTicketDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        couriers.MapGet("/stream", StreamAsync)
            // The upgrade carries no session header: the ticket is the credential, through its own scheme.
            .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = CourierStreamAuthentication.SchemeName })
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithSummary("WebSocket of courier events")
            .WithDescription("Authenticate with the ticket from POST /v1/c/stream/ticket, then read GET /v1/c/offers and GET /v1/c/orders/active once: events before the connection are lost.")
            .Produces(StatusCodes.Status101SwitchingProtocols)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task StreamAsync(HttpContext http, ICourierStreamSource streams, ClaimsPrincipal user)
    {
        var courierUserId = AccessClaims.UserIdOf(user);
        if (courierUserId == Guid.Empty)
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

        var slots = Slots.GetOrAdd(courierUserId, _ => new SemaphoreSlim(MaxCourierConnections, MaxCourierConnections));
        if (!await slots.WaitAsync(0, http.RequestAborted))
        {
            await CommonErrors.RateLimited.ToProblem().ExecuteAsync(http);
            return;
        }

        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
            // Subscribed before the upgrade: a frame published while the handshake runs is not lost.
            var subscription = await streams.SubscribeAsync(courierUserId, linked.Token);
            try
            {
                using var socket = await http.WebSockets.AcceptWebSocketAsync();
                await PumpAsync(socket, subscription, linked);
            }
            finally
            {
                await subscription.DisposeAsync();
            }
        }
        finally
        {
            slots.Release();
        }
    }

    private static async Task PumpAsync(WebSocket socket, ICourierStreamSubscription subscription, CancellationTokenSource local)
    {
        using var sendGate = new SemaphoreSlim(1, 1);
        var forward = ForwardAsync(socket, subscription.Frames, sendGate, local.Token);
        var drain = DrainAsync(socket, local.Token);
        await Task.WhenAny(forward, drain);
        await local.CancelAsync();
        try
        {
            await Task.WhenAll(forward, drain);
        }
        catch (Exception error) when (error is OperationCanceledException or WebSocketException or IOException)
        {
            // A dropped client is a normal end, not a fault.
        }

        if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, timeout.Token);
            }
            catch (Exception error) when (error is WebSocketException or IOException or OperationCanceledException)
            {
                // The peer is already gone.
            }
        }
    }

    private static async Task ForwardAsync(WebSocket socket, IAsyncEnumerable<CourierRealtimeFrame> frames,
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

    private static async Task DrainAsync(WebSocket socket, CancellationToken ct)
    {
        var buffer = new byte[MaxIncomingBytes];
        var received = 0;
        while (!ct.IsCancellationRequested)
        {
            var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return;
            }

            received += result.Count;
            if (received > MaxIncomingBytes)
            {
                return;
            }

            if (result.EndOfMessage)
            {
                received = 0;
            }
        }
    }
}

/// <summary>
/// Authenticates the courier WebSocket with the single-use ticket from the query string. It is a
/// real scheme, not an anonymous route: the ticket is the credential and the claim carries the
/// courier's identity and audience.
/// </summary>
internal sealed class CourierStreamAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, ISender sender)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "courier-stream-ticket";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var ticket = Request.Query["ticket"].ToString();
        if (string.IsNullOrEmpty(ticket))
        {
            return AuthenticateResult.NoResult();
        }

        var claim = await sender.Send(new ClaimCourierStreamTicketQuery(ticket), Context.RequestAborted);
        if (claim.IsFailure)
        {
            // The message never includes the ticket.
            return AuthenticateResult.Fail("The stream ticket is not valid.");
        }

        var userId = claim.Value.CourierUserId;
        var identity = new ClaimsIdentity(
        [
            new Claim(AccessClaims.Subject, userId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(AuthorizationPolicies.AudienceClaim, AuthorizationPolicies.Courier),
        ], SchemeName);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}
