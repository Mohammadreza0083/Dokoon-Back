using System.Text.Json;
using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Payments.Infrastructure.Persistence;

/// <summary>Audit and replay row of one gateway action, saved in the transaction of the change itself.</summary>
public sealed record BrowserGatewayActionRevision(Guid Id, Guid ActorUserId, Guid RequestKey, Guid GatewayId,
    GatewayAction Action, DateTimeOffset At, string? Reason, string? IpAddress, string PreviousStatus, string? ResponseJson);

public sealed class BrowserGatewayActionStore(PaymentsDbContext db, IBrowserGatewayStore gateways) : IBrowserGatewayActionStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<PaymentGatewaySetting>> ListForUpdateAsync(CancellationToken ct)
        => await db.GatewaySettings.Where(setting => setting.ArchivedAt == null)
            .OrderByDescending(setting => setting.IsDefault)
            .ThenBy(setting => setting.Priority)
            .ThenBy(setting => setting.Kind)
            .ToArrayAsync(ct);

    public async Task<GatewayActionReplay?> ReplayAsync(Guid actorUserId, Guid requestKey, CancellationToken ct)
    {
        var revision = await db.Set<BrowserGatewayActionRevision>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.ActorUserId == actorUserId && row.RequestKey == requestKey, ct);
        return revision is null ? null : new GatewayActionReplay(
            new GatewayActionChange(actorUserId, requestKey, revision.GatewayId, revision.Action, revision.Reason),
            revision.ResponseJson is null ? null : JsonSerializer.Deserialize<BrowserGateway>(revision.ResponseJson, Json));
    }

    public Task ReleaseDefaultAsync(CancellationToken ct)
        => db.GatewaySettings.Where(setting => setting.IsDefault)
            .ExecuteUpdateAsync(set => set.SetProperty(setting => setting.IsDefault, false), ct);

    public void Record(GatewayActionChange change, BrowserGateway? response, string previousStatus, DateTimeOffset at, string? ipAddress)
    {
        ArgumentNullException.ThrowIfNull(change);
        db.Set<BrowserGatewayActionRevision>().Add(new BrowserGatewayActionRevision(Ids.New(), change.ActorUserId,
            change.RequestKey, change.GatewayId, change.Action, at, change.Reason, ipAddress, previousStatus,
            response is null ? null : JsonSerializer.Serialize(response, Json)));
    }

    public async Task<bool> SaveTestAsync(GatewayActionChange change, string? credential, string previousStatus,
        DateTimeOffset at, string? ipAddress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(change);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await gateways.LockAsync(ct);
        var setting = await db.GatewaySettings
            .SingleOrDefaultAsync(row => row.Id == change.GatewayId && row.ArchivedAt == null, ct);
        if (setting is null) return false;

        if (credential is not null) setting.RecordPassedTest(credential, at);
        Record(change, null, previousStatus, at, ipAddress);
        setting.RecordAction(change.ActorUserId, GatewayAdminPolicy.AuditCode(change.Action), at);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}

internal sealed class BrowserGatewayActionRevisionConfiguration : IEntityTypeConfiguration<BrowserGatewayActionRevision>
{
    public void Configure(EntityTypeBuilder<BrowserGatewayActionRevision> builder)
    {
        builder.ToTable("gateway_action_revisions");
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => new { row.ActorUserId, row.RequestKey }).IsUnique();
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.Action).HasConversion<string>().HasMaxLength(16);
        builder.Property(row => row.Reason).HasMaxLength(500);
        builder.Property(row => row.IpAddress).HasMaxLength(64);
        builder.Property(row => row.PreviousStatus).HasMaxLength(8);
        builder.Property(row => row.ResponseJson).HasColumnType("jsonb");
    }
}
