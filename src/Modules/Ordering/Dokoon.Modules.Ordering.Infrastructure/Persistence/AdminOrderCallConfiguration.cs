using Dokoon.Modules.Ordering.Domain.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

internal sealed class AdminOrderCallConfiguration : IEntityTypeConfiguration<AdminOrderCall>
{
    public void Configure(EntityTypeBuilder<AdminOrderCall> builder)
    {
        builder.ToTable("admin_order_calls");
        builder.HasKey(call => call.Id);
        builder.Property(call => call.Id).ValueGeneratedNever();
        builder.Property(call => call.Party).HasMaxLength(16);
        builder.Property(call => call.Outcome).HasMaxLength(16);
        builder.Property(call => call.Note).HasMaxLength(500);
        builder.HasIndex(call => new { call.OrderId, call.At, call.Id });
        builder.HasOne<Order>().WithMany().HasForeignKey(call => call.OrderId).OnDelete(DeleteBehavior.Restrict);
    }
}
