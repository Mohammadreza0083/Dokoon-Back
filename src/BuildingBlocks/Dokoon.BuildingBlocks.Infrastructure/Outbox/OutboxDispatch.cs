using System.Collections.Concurrent;
using System.Reflection;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dokoon.BuildingBlocks.Infrastructure.Outbox;

/// <summary>Dispatches the runtime event type to its registered consumers in a fresh scope.</summary>
public sealed class InProcessOutboxPublisher(IServiceScopeFactory scopes) : IOutboxPublisher
{
    private delegate Task Dispatch(IServiceProvider services, IDomainEvent domainEvent, CancellationToken ct);

    private static readonly MethodInfo ConsumeMethod = typeof(InProcessOutboxPublisher)
        .GetMethod(nameof(ConsumeAsync), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static readonly ConcurrentDictionary<Type, Dispatch> Dispatchers = new();

    public async Task PublishAsync(IDomainEvent domainEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var dispatch = Dispatchers.GetOrAdd(domainEvent.GetType(),
            static eventType => ConsumeMethod.MakeGenericMethod(eventType).CreateDelegate<Dispatch>());
        await using var scope = scopes.CreateAsyncScope();
        await dispatch(scope.ServiceProvider, domainEvent, ct);
    }

    private static async Task ConsumeAsync<TEvent>(IServiceProvider services, IDomainEvent domainEvent, CancellationToken ct)
        where TEvent : IDomainEvent
    {
        foreach (var consumer in services.GetServices<IIntegrationEventConsumer<TEvent>>())
        {
            ct.ThrowIfCancellationRequested();
            await consumer.HandleAsync((TEvent)domainEvent, ct);
        }
    }
}

public sealed class OutboxDispatcherOptions
{
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(2);
    public int BatchSize { get; set; } = 50;
}

/// <summary>Drains one module's outbox in the background, in a new scope per batch.</summary>
public sealed partial class OutboxDispatcher<TContext>(
    IServiceScopeFactory scopes, OutboxDispatcherOptions options, TimeProvider clock, ILogger<OutboxDispatcher<TContext>>? logger = null)
    : BackgroundService where TContext : ModuleDbContext
{
    public async Task<int> DispatchOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<OutboxProcessor<TContext>>().ProcessBatchAsync(options.BatchSize, ct);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Interval, clock);
        do
        {
            try
            {
                await DispatchOnceAsync(stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                LogDispatchFailed(logger ?? NullLogger<OutboxDispatcher<TContext>>.Instance, typeof(TContext).Name, error.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox dispatch failed for {Context} ({ErrorType})")]
    private static partial void LogDispatchFailed(ILogger logger, string context, string errorType);
}

public static class OutboxDispatchRegistration
{
    public static IServiceCollection AddOutboxDispatcher<TContext>(this IServiceCollection services, Action<OutboxDispatcherOptions>? configure = null)
        where TContext : ModuleDbContext
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = new OutboxDispatcherOptions();
        configure?.Invoke(options);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.Interval, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.BatchSize, 1);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IOutboxPublisher, InProcessOutboxPublisher>();
        services.TryAddScoped<OutboxProcessor<TContext>>();
        services.AddHostedService<OutboxDispatcher<TContext>>(sp => new OutboxDispatcher<TContext>(
            sp.GetRequiredService<IServiceScopeFactory>(), options, sp.GetRequiredService<TimeProvider>(),
            sp.GetService<ILogger<OutboxDispatcher<TContext>>>()));
        return services;
    }
}
