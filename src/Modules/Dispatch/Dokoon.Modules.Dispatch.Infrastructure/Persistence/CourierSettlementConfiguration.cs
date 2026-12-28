using Dokoon.Modules.Dispatch.Domain.Finance;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

internal sealed class CourierSettlementConfiguration : IEntityTypeConfiguration<CourierSettlement>
{
    public void Configure(EntityTypeBuilder<CourierSettlement> builder)
    {
        builder.ToTable("courier_settlements");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.ShebaMasked).HasMaxLength(8);
        builder.Property(row => row.PaidAt).IsConcurrencyToken();
        builder.Property(row => row.FirstApprovedAt).IsConcurrencyToken();
        builder.Property(row => row.FirstApprovedBy).IsConcurrencyToken();
        builder.Property(row => row.FirstApprovalReason).HasMaxLength(500);
        builder.Property(row => row.FreezeReason).HasMaxLength(500);
        builder.Property(row => row.ConfirmationReason).HasMaxLength(500);
        builder.HasIndex(row => new { row.BeneficiaryId, row.IsFleet, row.PeriodStart })
            .IsUnique().HasFilter("city_id IS NULL");
        builder.HasIndex(row => new { row.CityId, row.PeriodStart, row.Id });
    }
}

internal sealed class CourierSettlementDeliveryConfiguration : IEntityTypeConfiguration<CourierSettlementDelivery>
{
    public void Configure(EntityTypeBuilder<CourierSettlementDelivery> builder)
    {
        builder.ToTable("courier_settlement_deliveries");
        builder.HasKey(row => row.DeliveryJobId);
        builder.Property(row => row.DeliveryJobId).ValueGeneratedNever();
        builder.HasOne<DeliveryJob>().WithOne().HasForeignKey<CourierSettlementDelivery>(row => row.DeliveryJobId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CourierSettlement>().WithMany().HasForeignKey(row => row.SettlementId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
