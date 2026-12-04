// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.BuildingBlocks.Infrastructure.Outbox;

/// <summary>
/// Delivers an outbox message to every <c>IIntegrationEventConsumer&lt;T&gt;</c> registered for its runtime
/// type, each in its own DI scope. Any handler failure is rethrown so the processor counts an attempt
/// and retries the message later. No handler at all is not an error.
/// </summary>
public sealed class InProcessOutboxPublisher(IServiceScopeFactory scopes) : IOutboxPublisher
{
    public Task PublishAsync(IDomainEvent domainEvent, CancellationToken ct) => throw new NotImplementedException();
}

public sealed class OutboxDispatcherOptions
{
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(2);
    public int BatchSize { get; set; } = 50;
}

/// <summary>Drains one module's outbox in the background, in a new scope per batch.</summary>
public sealed class OutboxDispatcher<TContext>(IServiceScopeFactory scopes, OutboxDispatcherOptions options, TimeProvider clock)
    : BackgroundService where TContext : ModuleDbContext
{
    /// <summary>One pass; returns how many messages were published. Public for tests.</summary>
    public Task<int> DispatchOnceAsync(CancellationToken ct) => throw new NotImplementedException();

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => throw new NotImplementedException();
}

public static class OutboxDispatchRegistration
{
    /// <summary>
    /// Registers the in-process publisher (once) and a background dispatcher for <typeparamref name="TContext"/>.
    /// Every module that raises integration events calls this for its own DbContext.
    /// </summary>
    public static IServiceCollection AddOutboxDispatcher<TContext>(this IServiceCollection services, Action<OutboxDispatcherOptions>? configure = null)
        where TContext : ModuleDbContext
        => throw new NotImplementedException();
}
