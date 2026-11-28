using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Dokoon.BuildingBlocks.Web.Observability;

/// <summary>One line per request. The query string is never logged: it can carry tokens.</summary>
public sealed partial class RequestLoggingMiddleware(
    RequestDelegate next, ILogger<RequestLoggingMiddleware> logger, TimeProvider clock)
{
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var started = clock.GetTimestamp();
        var completed = false;
        try
        {
            await next(context);
            completed = true;
        }
        finally
        {
            var status = completed ? context.Response.StatusCode : StatusCodes.Status500InternalServerError;
            var level = status >= 500 ? LogLevel.Error
                : context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase) ? LogLevel.Debug
                : LogLevel.Information;
            if (logger.IsEnabled(level))
            {
                var elapsed = clock.GetElapsedTime(started).TotalMilliseconds;
                LogRequest(logger, level, context.Request.Method, context.Request.Path.Value, status, elapsed);
            }
        }
    }

    [LoggerMessage(Message = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0} ms")]
    private static partial void LogRequest(
        ILogger logger, LogLevel level, string requestMethod, string? requestPath, int statusCode, double elapsed);
}
