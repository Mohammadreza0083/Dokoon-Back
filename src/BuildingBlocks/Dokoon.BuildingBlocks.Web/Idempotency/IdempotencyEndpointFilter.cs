using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dokoon.BuildingBlocks.Application.Idempotency;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Dokoon.BuildingBlocks.Web.Idempotency;

/// <summary>
/// Claims the <c>Idempotency-Key</c> header for the caller, replays a stored response, and completes or
/// releases the claim around the endpoint. The scope includes the user so one caller's key can never
/// return another caller's response.
/// </summary>
public sealed partial class IdempotencyEndpointFilter(IIdempotencyStore store, bool required,
    Func<EndpointFilterInvocationContext, ValueTask<object?>>? replaySuccess = null,
    Func<EndpointFilterInvocationContext, ValueTask<Result<string>>>? authorize = null, bool storeSuccess = true) : IEndpointFilter
{
    public const string HeaderName = "Idempotency-Key";
    public const string ReplayedHeaderName = "Idempotent-Replayed";
    public const int MaxKeyLength = 128;

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var http = context.HttpContext;
        var key = http.Request.Headers[HeaderName].ToString();
        if (key.Length == 0)
        {
            return required
                ? BadRequest("IDEMPOTENCY_KEY_REQUIRED", "The Idempotency-Key header is required.")
                : await next(context);
        }

        if (key.Length > MaxKeyLength || !KeyPattern().IsMatch(key))
        {
            return BadRequest("IDEMPOTENCY_KEY_INVALID", "The Idempotency-Key header is invalid.");
        }

        var scope = $"{http.User.FindFirstValue(ClaimTypes.NameIdentifier)}:{RouteTemplate(http)}";
        string? authorizationScope = null;
        if (authorize is not null)
        {
            var access = await authorize(context);
            if (access.IsFailure)
            {
                return access.Error.ToProblem();
            }

            authorizationScope = access.Value;
        }

        var requestHash = await RequestHashAsync(http, authorizationScope);
        var begin = await store.BeginAsync(scope, key, requestHash, http.RequestAborted);
        switch (begin)
        {
            case IdempotencyBegin.Replay replay:
                http.Response.Headers[ReplayedHeaderName] = "true";
                if (replay.Location is { Length: > 0 } location)
                {
                    http.Response.Headers.Location = location;
                }

                if (replaySuccess is not null && replay.StatusCode < StatusCodes.Status300MultipleChoices)
                {
                    return await replaySuccess(context);
                }

                if (replay.StatusCode == StatusCodes.Status204NoContent)
                {
                    return Results.NoContent();
                }

                // Stored 4xx bodies are ProblemDetails, so they replay with the problem content type.
                var contentType = replay.StatusCode >= StatusCodes.Status400BadRequest
                    ? "application/problem+json"
                    : "application/json";
                return Results.Content(replay.Body, contentType, statusCode: replay.StatusCode);
            case IdempotencyBegin.InProgress:
                return Problem(StatusCodes.Status409Conflict, "IDEMPOTENCY_IN_PROGRESS",
                    "A request with this Idempotency-Key is still running.");
            case IdempotencyBegin.Mismatch:
                return Problem(StatusCodes.Status422UnprocessableEntity, "IDEMPOTENCY_KEY_REUSED",
                    "This Idempotency-Key was already used for a different request.");
            case IdempotencyBegin.Started:
                break;
            default:
                throw new InvalidOperationException($"Unhandled idempotency claim {begin.GetType().Name}.");
        }

        object? result;
        try
        {
            result = await next(context);
        }
        catch
        {
            // The client may already be gone; the claim must be freed anyway.
            await store.ReleaseAsync(scope, key, CancellationToken.None);
            throw;
        }

        var status = StatusOf(result);
        if (IsStorable(status) && (storeSuccess || status >= StatusCodes.Status300MultipleChoices))
        {
            var rebuildOnReplay = replaySuccess is not null && status < StatusCodes.Status300MultipleChoices;
            var body = !rebuildOnReplay && result is IValueHttpResult { Value: { } value }
                ? JsonSerializer.Serialize(value, value.GetType(), SerializerOptions(http))
                : string.Empty;
            // Not RequestAborted: a client that drops after the handler committed must not strand the
            // claim as "in progress" (a retry would answer 409 for the whole lease).
            await store.CompleteAsync(scope, key, status, body, CancellationToken.None, LocationOf(result));
        }
        else
        {
            await store.ReleaseAsync(scope, key, CancellationToken.None);
        }

        return result;
    }

    /// <summary>Created results carry their resource URL; the replay must answer it too.</summary>
    private static string? LocationOf(object? result)
        => result?.GetType().GetProperty("Location")?.GetValue(result) as string;

    private static string RouteTemplate(HttpContext http)
        => (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? http.Request.Path.Value ?? string.Empty;

    private static int StatusOf(object? result) => result switch
    {
        IStatusCodeHttpResult { StatusCode: { } status } => status,
        _ => StatusCodes.Status200OK,
    };

    private static bool IsStorable(int status)
        => status is >= 200 and < 300 || status is StatusCodes.Status409Conflict or StatusCodes.Status422UnprocessableEntity;

    private static async Task<string> RequestHashAsync(HttpContext http, string? authorizationScope)
    {
        var request = http.Request;
        request.EnableBuffering();
        // The binder may already have read the body; the buffer keeps the bytes so rewind first.
        request.Body.Position = 0;
        if (request.HasFormContentType && request.ContentType?.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase) == true)
        {
            return await HashMultipartAsync(http, authorizationScope);
        }

        string body;
        using (var reader = new StreamReader(request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true))
        {
            body = await reader.ReadToEndAsync(http.RequestAborted);
        }

        request.Body.Position = 0;
        var raw = $"{request.Method}\n{request.Path.Value}\n{body}";
        if (authorizationScope is not null)
        {
            raw = $"{authorizationScope}\n{raw}";
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    private static async Task<string> HashMultipartAsync(HttpContext http, string? authorizationScope)
    {
        var request = http.Request;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var prefix = $"multipart\n{authorizationScope}\n{request.Method}\n{request.Path.Value}\n{request.ContentType}\n";
        hash.AppendData(Encoding.UTF8.GetBytes(prefix));
        var buffer = new byte[81_920];
        try
        {
            int read;
            while ((read = await request.Body.ReadAsync(buffer, http.RequestAborted)) > 0)
            {
                hash.AppendData(buffer.AsSpan(0, read));
            }

            return Convert.ToHexString(hash.GetHashAndReset());
        }
        finally
        {
            request.Body.Position = 0;
        }
    }

    private static JsonSerializerOptions SerializerOptions(HttpContext http)
        => http.RequestServices.GetService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>()?.Value.SerializerOptions
           ?? JsonSerializerOptions.Web;

    private static IResult BadRequest(string code, string message) => Problem(StatusCodes.Status400BadRequest, code, message);

    private static IResult Problem(int status, string code, string message)
        => Results.Problem(statusCode: status,
            extensions: new Dictionary<string, object?> { ["code"] = code, ["message"] = message });

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex KeyPattern();
}

public static class IdempotencyEndpointExtensions
{
    public static RouteHandlerBuilder RequireIdempotencyKey(this RouteHandlerBuilder endpoint)
        => AddFilter(endpoint, required: true);

    /// <summary>Reauthorizes access to the target and binds replay to the current data scope.</summary>
    public static RouteHandlerBuilder RequireIdempotencyKey(this RouteHandlerBuilder endpoint,
        Func<EndpointFilterInvocationContext, ValueTask<Result<string>>> authorize)
        => AddFilter(endpoint, required: true, authorize: authorize);

    /// <summary>
    /// For an answer that carries a secret: only concurrent use of the key is refused. The answer is never written
    /// to the store, so a repeated request runs again.
    /// </summary>
    public static RouteHandlerBuilder RequireIdempotencyKeyWithoutStoring(this RouteHandlerBuilder endpoint)
        => AddFilter(endpoint, required: true, storeSuccess: false);

    public static RouteHandlerBuilder AcceptIdempotencyKey(this RouteHandlerBuilder endpoint)
        => AddFilter(endpoint, required: false);

    /// <summary>Rebuilds successful responses that contain access-controlled data instead of caching their bodies.</summary>
    public static RouteHandlerBuilder AcceptIdempotencyKey(this RouteHandlerBuilder endpoint,
        Func<EndpointFilterInvocationContext, ValueTask<object?>> replaySuccess)
        => AddFilter(endpoint, required: false, replaySuccess);

    /// <summary>
    /// Keeps the request body readable for the idempotency filter. The filter runs after model binding,
    /// so the endpoint's own request delegate is wrapped to buffer the body before it is bound.
    /// </summary>
    private static void BufferBody(RouteHandlerBuilder endpoint)
        => endpoint.Add(builder =>
        {
            if (builder.RequestDelegate is not { } requestDelegate)
            {
                return;
            }

            builder.RequestDelegate = context =>
            {
                context.Request.EnableBuffering();
                return requestDelegate(context);
            };
        });

    private static RouteHandlerBuilder AddFilter(RouteHandlerBuilder endpoint, bool required,
        Func<EndpointFilterInvocationContext, ValueTask<object?>>? replaySuccess = null,
        Func<EndpointFilterInvocationContext, ValueTask<Result<string>>>? authorize = null, bool storeSuccess = true)
    {
        BufferBody(endpoint);
        return endpoint.AddEndpointFilterFactory((_, next) => invocation =>
        {
            var store = invocation.HttpContext.RequestServices.GetRequiredService<IIdempotencyStore>();
            return new IdempotencyEndpointFilter(store, required, replaySuccess, authorize, storeSuccess).InvokeAsync(invocation, next);
        });
    }
}
