using System.Text.Json;
using Dokoon.Modules.Content.Application.Admin;
using Dokoon.Modules.Content.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Content.Infrastructure;

public sealed record GeneralSettingsRevision(DateTimeOffset At, Guid ActorUserId, string Brand, string SettlementHolder,
    string SettlementShebaMasked, string BeforeJson, string AfterJson, string Reason, string? IpAddress)
{
    public long Id { get; private set; }
}

public sealed class AdminGeneralSettingsStore(ContentDbContext db) : IAdminGeneralSettingsStore
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public Task<GeneralSettingsMetadata?> ReadAsync(CancellationToken ct)
        => db.Set<GeneralSettingsRevision>().AsNoTracking().OrderByDescending(row => row.Id)
            .Select(row => new GeneralSettingsMetadata(row.Brand, row.SettlementHolder, row.SettlementShebaMasked))
            .FirstOrDefaultAsync(ct);

    public void Append(GeneralSettingsAudit before, GeneralSettingsAudit after, Guid actorUserId, DateTimeOffset at, string reason,
        string? ip)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        db.Set<GeneralSettingsRevision>().Add(new GeneralSettingsRevision(at, actorUserId, after.Metadata.Brand,
            after.Metadata.SettlementHolder, after.Metadata.SettlementShebaMasked, JsonSerializer.Serialize(before, Wire),
            JsonSerializer.Serialize(after, Wire), reason, ip));
    }
}

internal sealed class GeneralSettingsRevisionConfiguration : IEntityTypeConfiguration<GeneralSettingsRevision>
{
    public void Configure(EntityTypeBuilder<GeneralSettingsRevision> builder)
    {
        builder.ToTable("general_settings_revisions");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).UseIdentityAlwaysColumn();
        builder.Property(row => row.Brand).HasMaxLength(40);
        builder.Property(row => row.SettlementHolder).HasMaxLength(80);
        builder.Property(row => row.SettlementShebaMasked).HasMaxLength(40);
        builder.Property(row => row.Reason).HasMaxLength(500);
        builder.Property(row => row.IpAddress).HasMaxLength(64);
        builder.Property(row => row.BeforeJson).HasColumnType("jsonb");
        builder.Property(row => row.AfterJson).HasColumnType("jsonb");
    }
}
