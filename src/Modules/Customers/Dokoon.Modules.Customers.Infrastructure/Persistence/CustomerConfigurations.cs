using Dokoon.Modules.Customers.Domain.Addresses;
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

internal sealed class CustomerAdminActionConfiguration : IEntityTypeConfiguration<CustomerAdminAction>
{
    public void Configure(EntityTypeBuilder<CustomerAdminAction> builder)
    {
        builder.ToTable("admin_actions");
        builder.HasKey(action => action.Id);
        builder.Property(action => action.Id).ValueGeneratedNever();
        builder.Property(action => action.Action).HasMaxLength(48).IsRequired();
        builder.Property(action => action.Reason).HasMaxLength(500).IsRequired();
        builder.HasIndex(action => new { action.CustomerId, action.OccurredAt });
        builder.HasIndex(action => action.CustomerId).IsUnique().HasFilter("action = 'CUSTOMER_DELETION_REQUESTED'");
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
        builder.HasIndex(x => new { x.UserId, x.SessionId });
    }
}

internal sealed class AddressConfiguration : IEntityTypeConfiguration<Address>
{
    public void Configure(EntityTypeBuilder<Address> builder)
    {
        builder.ToTable("addresses");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Ignore(x => x.Location);
        builder.Ignore(x => x.IsDeleted);
        builder.Property(x => x.Title).HasMaxLength(Address.TitleMaxLength).IsRequired();
        builder.Property(x => x.FullText).HasMaxLength(Address.FullTextMaxLength).IsRequired();
        builder.Property(x => x.Plaque).HasMaxLength(Address.PlaqueMaxLength);
        builder.Property(x => x.Unit).HasMaxLength(Address.UnitMaxLength);
        builder.Property(x => x.RecipientName).HasMaxLength(Address.RecipientNameMaxLength).IsRequired();
        builder.Property(x => x.RecipientPhone).HasMaxLength(16).IsRequired();

        // The paging order of OwnedAddressesSpec, over live rows only.
        builder.HasIndex(x => new { x.UserId, x.CreatedAt, x.Id }).HasFilter("deleted_at IS NULL");
    }
}
