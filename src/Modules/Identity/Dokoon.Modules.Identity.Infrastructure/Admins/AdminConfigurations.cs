using Dokoon.Modules.Identity.Domain.Admins;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Identity.Infrastructure.Admins;

internal sealed class AdminUserConfiguration : IEntityTypeConfiguration<AdminUser>
{
    public void Configure(EntityTypeBuilder<AdminUser> builder)
    {
        builder.ToTable("admin_users");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Phone).HasMaxLength(16).IsRequired();
        builder.Property(x => x.PasswordHash).HasMaxLength(256);
        builder.Ignore(x => x.NeedsPassword);
        builder.Property<List<string>>("_permissions").HasColumnName("permissions").HasColumnType("text[]").IsRequired();
        builder.Ignore(x => x.Permissions);
        builder.HasIndex(x => x.Phone).IsUnique();
    }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_entries");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Action).HasMaxLength(64).IsRequired();
        builder.Property(x => x.TargetType).HasMaxLength(64);
        builder.Property(x => x.TargetId).HasMaxLength(64);
        builder.Property(x => x.Details).HasMaxLength(2000);
        builder.HasIndex(x => x.OccurredAt);
        builder.HasIndex(x => x.ActorId);
    }
}

/// <summary>Password failures; written only through raw SQL on its own connection (see <c>AdminLockout</c>).</summary>
public sealed class AdminLockoutRow
{
    public Guid AdminId { get; set; }
    public int Failures { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
}

internal sealed class AdminLockoutConfiguration : IEntityTypeConfiguration<AdminLockoutRow>
{
    public void Configure(EntityTypeBuilder<AdminLockoutRow> builder)
    {
        builder.ToTable("admin_lockouts");
        builder.HasKey(x => x.AdminId);
        builder.Property(x => x.AdminId).ValueGeneratedNever();
    }
}

/// <summary>One-time setup token, stored as a keyed hash only.</summary>
public sealed class AdminSetupTokenRow
{
    public string TokenHash { get; set; } = string.Empty;
    public Guid AdminId { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
}

internal sealed class AdminSetupTokenConfiguration : IEntityTypeConfiguration<AdminSetupTokenRow>
{
    public void Configure(EntityTypeBuilder<AdminSetupTokenRow> builder)
    {
        builder.ToTable("admin_setup_tokens");
        builder.HasKey(x => x.TokenHash);
        builder.Property(x => x.TokenHash).HasMaxLength(64);
        builder.HasIndex(x => x.AdminId);
    }
}
