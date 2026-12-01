using System.Text.Json;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Dokoon.BuildingBlocks.Infrastructure.Outbox;

/// <summary>Turns raised domain events into outbox rows inside the same SaveChanges.</summary>
public sealed class OutboxInterceptor : SaveChangesInterceptor
{
    public static readonly OutboxInterceptor Instance = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData?.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Collect(eventData?.Context);
        return ValueTask.FromResult(result);
    }

    private static void Collect(DbContext? context)
    {
        if (context is not ModuleDbContext)
        {
            return;
        }

        var sources = context.ChangeTracker.Entries<IHasDomainEvents>()
            .Select(e => e.Entity)
            .Where(e => e.DomainEvents.Count > 0)
            .ToList();

        foreach (var source in sources)
        {
            foreach (var domainEvent in source.DomainEvents)
            {
                var type = domainEvent.GetType();
                context.Set<OutboxMessage>().Add(new OutboxMessage
                {
                    Id = domainEvent.EventId,
                    Type = $"{type.FullName}, {type.Assembly.GetName().Name}",
                    Payload = JsonSerializer.Serialize(domainEvent, type),
                    OccurredAt = domainEvent.OccurredAt,
                });
            }

            source.ClearDomainEvents();
        }
    }
}
