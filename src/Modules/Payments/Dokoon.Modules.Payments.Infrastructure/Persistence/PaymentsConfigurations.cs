// TDD skeleton (E8)
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Payments.Infrastructure.Persistence;

internal sealed class PaymentGatewaySettingConfiguration : IEntityTypeConfiguration<PaymentGatewaySetting>
{
    public void Configure(EntityTypeBuilder<PaymentGatewaySetting> builder)
    {
        builder.ToTable("gateway_settings", table => table.HasCheckConstraint("ck_gateway_settings_state",
            "(NOT is_default OR enabled) AND (archived_at IS NULL OR NOT enabled)"));
        builder.HasKey(setting => setting.Id);
        builder.Property(setting => setting.Id).ValueGeneratedNever();
        builder.Property(setting => setting.Kind).HasMaxLength(32);
        builder.Property(setting => setting.DisplayName).HasMaxLength(40);
        builder.Property(setting => setting.FeePercent).HasPrecision(5, 2);
        builder.Property(setting => setting.TestedCredential).HasMaxLength(64);
        builder.HasIndex(setting => setting.Kind).IsUnique();
        builder.HasIndex(setting => setting.IsDefault).IsUnique().HasFilter("is_default");
    }
}

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments", table => table.HasCheckConstraint("ck_payment_purpose",
            "(purpose = 'order' AND order_id IS NOT NULL AND restaurant_id IS NULL AND return_app IS NULL) OR " +
            "(purpose = 'restaurant_debt' AND order_id IS NULL AND restaurant_id IS NOT NULL AND return_app IN ('restaurant-web', 'restaurant-android') AND return_app IS NOT NULL)"));
        builder.Property(payment => payment.Purpose).HasMaxLength(32);
        builder.Property(payment => payment.ReturnApp).HasMaxLength(32);
        builder.HasIndex(payment => new { payment.RestaurantId, payment.CreatedAt });
        builder.HasKey(payment => payment.Id);
        builder.Property(payment => payment.Id).ValueGeneratedNever();
        builder.Property(payment => payment.Kind).HasMaxLength(32);
        builder.Property(payment => payment.ProviderRef).HasMaxLength(128);
        builder.Property(payment => payment.RefNumber).HasMaxLength(128);
        builder.Property(payment => payment.CardMask).HasMaxLength(32);
        builder.Property(payment => payment.FailureReason).HasMaxLength(64);
        builder.Property(payment => payment.Status).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(payment => new { payment.Kind, payment.ProviderRef }).IsUnique();
        builder.HasIndex(payment => payment.OrderId);
        builder.HasIndex(payment => new { payment.Status, payment.ExpiresAt });
    }
}

internal sealed class RefundConfiguration : IEntityTypeConfiguration<Refund>
{
    public void Configure(EntityTypeBuilder<Refund> builder)
    {
        builder.ToTable("refunds");
        builder.HasKey(refund => refund.Id);
        builder.Property(refund => refund.Id).ValueGeneratedNever();
        builder.Property(refund => refund.Reason).HasMaxLength(64);
        builder.Property(refund => refund.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(refund => refund.BankReference).HasMaxLength(64);
        builder.Property(refund => refund.FailureReason).HasMaxLength(64);
        builder.HasIndex(refund => new { refund.PaymentId, refund.Reason }).IsUnique();
        builder.HasOne<Payment>().WithMany().HasForeignKey(refund => refund.PaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(refund => new { refund.Status, refund.CreatedAt, refund.Id });
    }
}

internal sealed class ReconciliationRunConfiguration : IEntityTypeConfiguration<ReconciliationRun>
{
    public void Configure(EntityTypeBuilder<ReconciliationRun> builder)
    {
        builder.ToTable("reconciliation_runs");
        builder.HasKey(run => run.Id);
        builder.Property(run => run.Id).ValueGeneratedNever();
        builder.HasIndex(run => run.Day).IsUnique();
    }
}
