using System.Text.Json;
using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Payments.Infrastructure.Persistence;

public sealed record BrowserGatewayRevision(Guid Id, Guid ActorUserId, Guid RequestKey, Guid GatewayId, Guid? TargetId,
    string? Provider, DateTimeOffset At, string Reason, string? IpAddress, string? PreviousName, decimal? PreviousFee,
    string ResponseJson);

public sealed class BrowserGatewayStore(PaymentsDbContext db) : IBrowserGatewayStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyDictionary<string, BrowserGatewayActivity>> ActivityAsync(DateTimeOffset cutoff, CancellationToken ct)
    {
        var payments = await db.Payments.AsNoTracking().GroupBy(payment => payment.Kind).Select(group => new
        {
            Kind = group.Key,
            Pending = group.Count(payment => payment.Status == PaymentStatus.Initiated),
            Successes = group.Count(payment => payment.SettledAt >= cutoff && payment.Status == PaymentStatus.Succeeded),
            Completed = group.Count(payment => payment.SettledAt >= cutoff && payment.Status != PaymentStatus.Initiated),
            LastTxnAt = group.Max(payment => payment.SettledAt ?? payment.CreatedAt),
        }).ToArrayAsync(ct);
        var refunds = await (from refund in db.Refunds.AsNoTracking()
                             join payment in db.Payments.AsNoTracking() on refund.PaymentId equals payment.Id
                             where refund.Status == RefundStatus.Pending || refund.Status == RefundStatus.ManualRequired
                             group refund by payment.Kind into groupByKind
                             select new { Kind = groupByKind.Key, Count = groupByKind.Count() })
            .ToDictionaryAsync(row => row.Kind, row => row.Count, ct);
        return payments.ToDictionary(row => row.Kind, row => new BrowserGatewayActivity(row.Pending,
            refunds.GetValueOrDefault(row.Kind), row.Successes, row.Completed, row.LastTxnAt), StringComparer.Ordinal);
    }

    public Task LockAsync(CancellationToken ct)
        => db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(172846, 1)", ct);

    public async Task<GatewayPresentationReplay?> ReplayAsync(Guid actorUserId, Guid requestKey, CancellationToken ct)
    {
        var revision = await db.Set<BrowserGatewayRevision>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.ActorUserId == actorUserId && row.RequestKey == requestKey, ct);
        if (revision is null) return null;

        var response = JsonSerializer.Deserialize<BrowserGateway>(revision.ResponseJson, Json)
            ?? throw new InvalidOperationException("Missing gateway revision response.");
        var change = new GatewayPresentationChange(actorUserId, requestKey, revision.TargetId, revision.Provider,
            response.Name, response.FeePercent!.Value, revision.Reason);
        return new GatewayPresentationReplay(change, response);
    }

    public void Record(GatewayPresentationChange change, BrowserGateway response, string? previousName, decimal? previousFee,
        DateTimeOffset at, string? ipAddress)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(response);
        db.Set<BrowserGatewayRevision>().Add(new BrowserGatewayRevision(Ids.New(), change.ActorUserId, change.RequestKey,
            response.Id, change.TargetId, change.Provider, at, change.Reason, ipAddress, previousName, previousFee,
            JsonSerializer.Serialize(response, Json)));
    }
}

internal sealed class BrowserGatewayRevisionConfiguration : IEntityTypeConfiguration<BrowserGatewayRevision>
{
    public void Configure(EntityTypeBuilder<BrowserGatewayRevision> builder)
    {
        builder.ToTable("gateway_presentation_revisions");
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => new { row.ActorUserId, row.RequestKey }).IsUnique();
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.Provider).HasMaxLength(40);
        builder.Property(row => row.Reason).HasMaxLength(500);
        builder.Property(row => row.IpAddress).HasMaxLength(64);
        builder.Property(row => row.PreviousName).HasMaxLength(40);
        builder.Property(row => row.PreviousFee).HasPrecision(5, 2);
        builder.Property(row => row.ResponseJson).HasColumnType("jsonb");
    }
}
