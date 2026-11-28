using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.BuildingBlocks.Infrastructure.Inbox;

public sealed class InboxMessage
{
    public Guid MessageId { get; init; }
    public required string Consumer { get; init; }
    public DateTimeOffset ProcessedAt { get; init; }
}

internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("inbox_messages");
        builder.HasKey(x => new { x.MessageId, x.Consumer });
        builder.Property(x => x.Consumer).HasMaxLength(200);
    }
}

public sealed class InboxGuard<TContext>(TContext db) where TContext : ModuleDbContext
{
    /// <returns>True the first time this consumer sees the message.</returns>
    public async Task<bool> TryMarkProcessedAsync(Guid messageId, string consumer, CancellationToken ct)
    {
        var sql = "INSERT INTO \"" + db.Schema + "\".inbox_messages (message_id, consumer, processed_at) "
                  + "VALUES ({0}, {1}, now()) ON CONFLICT DO NOTHING";
#pragma warning disable EF1002, EF1003
        return await db.Database.ExecuteSqlRawAsync(sql, [messageId, consumer], ct) == 1;
#pragma warning restore EF1002, EF1003
    }
}
