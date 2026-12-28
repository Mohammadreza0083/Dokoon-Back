using System.Text.Json;
using Dokoon.Modules.Ordering.Application.Admin;
using Dokoon.Modules.Ordering.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

public sealed record OrderLimitRevision(DateTimeOffset At, Guid ActorUserId, string Reason, string? IpAddress,
    string PreviousPolicyJson, string PolicyJson)
{
    public long Id { get; private set; }
}

public sealed class AdminOrderLimitStore(OrderingDbContext db) : IAdminOrderLimitStore
{
    private static readonly OrderStuckLimits Default = new(5, 3, 5, 10);
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public async Task<OrderStuckLimits> ReadAsync(CancellationToken ct)
    {
        var current = await db.Set<OrderLimitRevision>().AsNoTracking().OrderByDescending(revision => revision.Id)
            .Select(revision => revision.PolicyJson).FirstOrDefaultAsync(ct);
        return current is null ? Default
            : JsonSerializer.Deserialize<OrderStuckLimits>(current, WebJson) ?? throw new InvalidOperationException("Missing order limits.");
    }

    public async Task AppendAsync(OrderStuckLimits limits, Guid actorUserId, DateTimeOffset at, string reason,
        string? ip, CancellationToken ct)
    {
        // The transaction serializes revision writers so each before value is the preceding committed policy.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(172845, 1)", ct);
        var previous = await ReadAsync(ct);
        db.Set<OrderLimitRevision>().Add(new OrderLimitRevision(at, actorUserId, reason, ip,
            JsonSerializer.Serialize(previous, WebJson), JsonSerializer.Serialize(limits, WebJson)));
    }
}

internal sealed class OrderLimitRevisionConfiguration : IEntityTypeConfiguration<OrderLimitRevision>
{
    public void Configure(EntityTypeBuilder<OrderLimitRevision> builder)
    {
        builder.ToTable("order_limit_revisions");
        builder.HasKey(revision => revision.Id);
        builder.Property(revision => revision.Id).UseIdentityAlwaysColumn();
        builder.Property(revision => revision.Reason).HasMaxLength(500);
        builder.Property(revision => revision.IpAddress).HasMaxLength(64);
        builder.Property(revision => revision.PreviousPolicyJson).HasColumnType("jsonb");
        builder.Property(revision => revision.PolicyJson).HasColumnType("jsonb");
    }
}
