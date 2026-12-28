using System.Text.Json;
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

public sealed record DispatchWavePolicyRevision(Guid Id, DateTimeOffset At, Guid ActorUserId, string Reason,
    string PreviousPolicyJson, string PolicyJson);

public sealed class DispatchWavePolicyStore(DispatchDbContext db) : IDispatchWavePolicyStore
{
    public async Task<DispatchWavePolicy> ReadAsync(CancellationToken ct)
    {
        var json = await db.Set<DispatchWavePolicyRevision>().AsNoTracking().OrderByDescending(revision => revision.At)
            .ThenByDescending(revision => revision.Id).Select(revision => revision.PolicyJson).FirstOrDefaultAsync(ct);
        return json is null ? DispatchWavePolicy.Default
            : JsonSerializer.Deserialize<DispatchWavePolicy>(json) ?? throw new InvalidOperationException("Missing dispatch policy.");
    }

    public async Task WriteAsync(DispatchWavePolicy policy, Guid actorUserId, DateTimeOffset now, string reason, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(policy);
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(175943, 1)", ct);
        var previous = await ReadAsync(ct);
        db.Set<DispatchWavePolicyRevision>().Add(new DispatchWavePolicyRevision(Ids.New(), now, actorUserId, reason,
            JsonSerializer.Serialize(previous), JsonSerializer.Serialize(policy)));
    }
}

internal sealed class DispatchWavePolicyRevisionConfiguration : IEntityTypeConfiguration<DispatchWavePolicyRevision>
{
    public void Configure(EntityTypeBuilder<DispatchWavePolicyRevision> builder)
    {
        builder.ToTable("wave_policy_revisions");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.Reason).HasMaxLength(500);
        builder.Property(row => row.PolicyJson).HasColumnType("jsonb");
        builder.Property(row => row.PreviousPolicyJson).HasColumnType("jsonb");
        builder.HasIndex(row => new { row.At, row.Id });
    }
}
