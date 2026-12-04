using Dokoon.Modules.Customers.Domain.Devices;
using Dokoon.Modules.Customers.Domain.Profiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Customers.Infrastructure.Persistence;

internal sealed class CustomerProfileConfiguration : IEntityTypeConfiguration<CustomerProfile>
{
    public void Configure(EntityTypeBuilder<CustomerProfile> builder)
    {
        builder.ToTable("profiles");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever(); // the Identity user id; no FK across schemas
        builder.Ignore(x => x.IsDeleted);
        builder.Property(x => x.Name).HasMaxLength(CustomerProfile.NameMaxLength);
        builder.Property(x => x.ReferralCode).HasMaxLength(16).IsRequired();
        builder.Property(x => x.ReferredBy).HasMaxLength(16);
        builder.HasIndex(x => x.ReferralCode).IsUnique();
        builder.HasIndex(x => x.DeletedAt).HasFilter("deleted_at IS NOT NULL AND anonymized_at IS NULL");
    }
}

internal sealed class CustomerSettingsConfiguration : IEntityTypeConfiguration<CustomerSettings>
{
    public void Configure(EntityTypeBuilder<CustomerSettings> builder)
    {
        builder.ToTable("settings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever(); // the Identity user id
    }
}

internal sealed class PushDeviceConfiguration : IEntityTypeConfiguration<PushDevice>
{
    public void Configure(EntityTypeBuilder<PushDevice> builder)
    {
        builder.ToTable("push_devices");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Channel).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Platform).HasMaxLength(16);
        builder.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
        builder.Property(x => x.TokenCipher).IsRequired();
        builder.HasIndex(x => x.TokenHash).IsUnique();
        builder.HasIndex(x => new { x.UserId, x.LastSeenAt });
    }
}
