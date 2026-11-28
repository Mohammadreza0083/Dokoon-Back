using Dokoon.BuildingBlocks.Application.Behaviors;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.BuildingBlocks.Application.Tests;

public sealed class LoggingBehaviorTests
{
    [Fact]
    public async Task Logs_request_type_but_never_property_values()
    {
        var logger = new FakeLogger<LoggingBehavior<PingCommand, Result<string>>>();
        var behavior = new LoggingBehavior<PingCommand, Result<string>>(logger, new FakeTimeProvider());

        await behavior.Handle(new PingCommand("secret-value"), (_, _) => ValueTask.FromResult<Result<string>>(new Error("X_FAILED", "x", ErrorKind.Conflict)), TestContext.Current.CancellationToken);

        var records = logger.Collector.GetSnapshot();
        records.ShouldContain(r => r.Message.Contains("PingCommand"));
        records.ShouldContain(r => r.Level == LogLevel.Warning && r.Message.Contains("X_FAILED"));
        records.ShouldNotContain(r => r.Message.Contains("secret-value"));
        records.SelectMany(r => r.StructuredState ?? []).ShouldNotContain(kv => kv.Value == "secret-value");
    }
}
