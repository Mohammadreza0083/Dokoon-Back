using Dokoon.SharedKernel;
using Mediator;
using Microsoft.Extensions.Logging;

namespace Dokoon.BuildingBlocks.Application.Behaviors;

/// <summary>Logs the request type, duration and error code. Never the request's values.</summary>
public sealed partial class LoggingBehavior<TMessage, TResponse>(
    ILogger<LoggingBehavior<TMessage, TResponse>> logger, TimeProvider clock)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IMessage
{
    public async ValueTask<TResponse> Handle(
        TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken cancellationToken)
    {
        var started = clock.GetTimestamp();
        var response = await next(message, cancellationToken);
        var elapsedMs = clock.GetElapsedTime(started).TotalMilliseconds;

        if (response is IResultBase { IsFailure: true } failed)
        {
            LogFailed(logger, typeof(TMessage).Name, failed.Error.Code, elapsedMs);
        }
        else
        {
            LogHandled(logger, typeof(TMessage).Name, elapsedMs);
        }

        return response;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Handled {RequestType} in {ElapsedMs:0.0} ms")]
    private static partial void LogHandled(ILogger logger, string requestType, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{RequestType} failed with {ErrorCode} in {ElapsedMs:0.0} ms")]
    private static partial void LogFailed(ILogger logger, string requestType, string errorCode, double elapsedMs);
}
