using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Payments.Infrastructure.Persistence;

internal sealed class AdminPaymentActionConfiguration : IEntityTypeConfiguration<AdminPaymentAction>
{
    public void Configure(EntityTypeBuilder<AdminPaymentAction> builder)
    {
        builder.ToTable("admin_payment_actions");
        builder.HasKey(action => action.Id);
        builder.Property(action => action.Id).ValueGeneratedNever();
        builder.Property(action => action.Kind).HasMaxLength(16);
        builder.Property(action => action.Payer).HasMaxLength(16);
        builder.Property(action => action.ReasonCode).HasMaxLength(32);
        builder.Property(action => action.TicketId).HasMaxLength(64);
        builder.Property(action => action.Reason).HasMaxLength(500);
        builder.Property(action => action.IpAddress).HasMaxLength(64);
        builder.Property(action => action.ResponseJson).HasColumnType("jsonb");
        builder.HasIndex(action => new { action.ActorUserId, action.RequestKey }).IsUnique();
        builder.HasOne<Payment>().WithMany().HasForeignKey(action => action.PaymentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Refund>().WithOne().HasForeignKey<AdminPaymentAction>(action => action.RefundId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
