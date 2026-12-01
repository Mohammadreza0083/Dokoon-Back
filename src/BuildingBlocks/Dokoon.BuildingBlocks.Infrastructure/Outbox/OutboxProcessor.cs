using System.Text.Json;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.BuildingBlocks.Infrastructure.Outbox;

public interface IOutboxPublisher
{
    Task PublishAsync(IDomainEvent domainEvent, CancellationToken ct);
}

public static class OutboxProcessor
{
    /// <summary>After this many failures a message stays in the table for a human to look at.</summary>
    public const int MaxAttempts = 5;
}

public sealed class OutboxProcessor<TContext>(TContext db, IOutboxPublisher publisher, TimeProvider clock)
    where TContext : ModuleDbContext
{
    /// <returns>How many messages were published.</returns>
    public async Task<int> ProcessBatchAsync(int batchSize, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // SKIP LOCKED lets several instances drain the queue without publishing a row twice.
        // Only the schema (validated by ModuleDbContext) is concatenated; values are parameters.
        var sql = "SELECT * FROM \"" + db.Schema + "\".outbox_messages "
                  + "WHERE processed_at IS NULL AND attempts < {0} ORDER BY occurred_at LIMIT {1} FOR UPDATE SKIP LOCKED";
#pragma warning disable EF1002, EF1003
        var batch = await db.Set<OutboxMessage>().FromSqlRaw(sql, OutboxProcessor.MaxAttempts, batchSize).ToListAsync(ct);
#pragma warning restore EF1002, EF1003

        var published = 0;
        foreach (var message in batch)
        {
            try
            {
                await publisher.PublishAsync(Deserialize(message), ct);
                message.ProcessedAt = clock.GetUtcNow();
                message.Error = null;
                published++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                message.Attempts++;
                message.Error = ex.Message.Length > OutboxMessage.MaxErrorLength
                    ? ex.Message[..OutboxMessage.MaxErrorLength]
                    : ex.Message;
            }
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return published;
    }

    private static IDomainEvent Deserialize(OutboxMessage message)
    {
        // The type name comes from the database: only domain events may ever be instantiated.
        var type = Type.GetType(message.Type);
        if (type is null || !typeof(IDomainEvent).IsAssignableFrom(type))
        {
            throw new InvalidOperationException($"'{message.Type}' is not a known domain event.");
        }

        return (IDomainEvent)JsonSerializer.Deserialize(message.Payload, type)!;
    }
}
