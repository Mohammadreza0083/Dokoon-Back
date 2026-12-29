using Dokoon.BuildingBlocks.Infrastructure.Security;
using Dokoon.Modules.Onboarding.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence;

internal sealed class RestaurantApplicationConfiguration : IEntityTypeConfiguration<RestaurantApplication>
{
    public void Configure(EntityTypeBuilder<RestaurantApplication> builder)
    {
        builder.ToTable("restaurant_applications");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Name).HasMaxLength(RestaurantApplication.NameMaxLength).IsRequired();
        builder.Property(x => x.AddressText).HasMaxLength(RestaurantApplication.AddressMaxLength).IsRequired();
        builder.Property(x => x.Sheba).HasColumnName("sheba").HasConversion<ShebaEncryptionConverter>().HasMaxLength(FieldEncryption.ColumnLength).IsRequired();
        builder.Property(x => x.DeliveryProvider).HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.RejectReason).HasMaxLength(RestaurantApplication.RejectReasonMaxLength);
        builder.HasIndex(x => x.ManagerUserId).IsUnique();
        builder.HasIndex(x => x.CityId);
        builder.Property(x => x.Version).HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
    }
}

internal sealed class PartnerDocumentConfiguration : IEntityTypeConfiguration<PartnerDocument>
{
    public void Configure(EntityTypeBuilder<PartnerDocument> builder)
    {
        builder.ToTable("partner_documents");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.RejectReason).HasMaxLength(PartnerDocument.RejectReasonMaxLength);
        builder.Property(x => x.ExpiresAt).HasColumnType("date");
        builder.Property(x => x.LastExpiryNotice).HasMaxLength(8);
        // One live row per owner, kind and type: a renewal updates it instead of adding another.
        builder.HasIndex(x => new { x.OwnerUserId, x.Kind, x.DocTypeId }).IsUnique();
        builder.HasIndex(x => new { x.Status, x.ExpiresAt });
    }
}

internal sealed class CourierConfiguration : IEntityTypeConfiguration<Courier>
{
    public void Configure(EntityTypeBuilder<Courier> builder)
    {
        builder.ToTable("couriers");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Name).HasMaxLength(Courier.NameMaxLength).IsRequired();
        builder.Property(x => x.NationalId).HasConversion<NationalIdEncryptionConverter>().HasMaxLength(FieldEncryption.ColumnLength);
        builder.Property(x => x.Plate).HasMaxLength(Courier.PlateMaxLength);
        builder.Property(x => x.Sheba).HasConversion<ShebaEncryptionConverter>().HasMaxLength(FieldEncryption.ColumnLength);
        builder.Property(x => x.VehicleType).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.RejectReason).HasMaxLength(Courier.RejectReasonMaxLength);
        builder.Property(x => x.Version).HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
        builder.HasIndex(x => x.UserId).IsUnique();
        builder.HasIndex(x => x.FleetId);
        builder.HasIndex(x => x.CityId);
    }
}

internal sealed class FleetConfiguration : IEntityTypeConfiguration<Fleet>
{
    public void Configure(EntityTypeBuilder<Fleet> builder)
    {
        builder.ToTable("fleets");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Name).HasMaxLength(Fleet.NameMaxLength).IsRequired();
        builder.Property(x => x.Type).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Sheba).HasConversion<ShebaEncryptionConverter>().HasMaxLength(FieldEncryption.ColumnLength);
        builder.Property(x => x.Version).HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
        builder.Property(x => x.CommissionRate).HasPrecision(5, 2);
        builder.Property(x => x.CommissionReason).HasMaxLength(500);
        builder.HasIndex(x => x.ManagerUserId).IsUnique();
        builder.HasIndex(x => x.CityId);
    }
}

internal sealed class ShebaChangeRequestConfiguration : IEntityTypeConfiguration<ShebaChangeRequest>
{
    public void Configure(EntityTypeBuilder<ShebaChangeRequest> builder)
    {
        builder.ToTable("sheba_change_requests");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.NewSheba).HasConversion<ShebaEncryptionConverter>().HasMaxLength(FieldEncryption.ColumnLength).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.PreviousSheba).HasConversion<ShebaEncryptionConverter>().HasMaxLength(FieldEncryption.ColumnLength);
        builder.Property(x => x.DecisionReason).HasMaxLength(ShebaChangeRequest.ReasonMaxLength);
        builder.HasIndex(x => new { x.Status, x.RequestedAt, x.Id });
        // One open request per partner: a second pending insert loses in the database too.
        builder.HasIndex(x => new { x.UserId, x.Kind }).IsUnique().HasFilter("status = 'Pending'");
    }
}

internal sealed class PayoutAccountConfiguration : IEntityTypeConfiguration<PayoutAccount>
{
    public void Configure(EntityTypeBuilder<PayoutAccount> builder)
    {
        builder.ToTable("payout_accounts");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Sheba).HasConversion<ShebaEncryptionConverter>().HasMaxLength(FieldEncryption.ColumnLength).IsRequired();
        builder.Property(x => x.HolderName).HasMaxLength(PayoutAccount.HolderNameMaxLength).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(PayoutAccount.ReasonMaxLength).IsRequired();
        builder.HasIndex(x => new { x.Kind, x.BeneficiaryId, x.VerifiedAt });
    }
}
