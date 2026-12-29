using System.Text.Json;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NetTopologySuite.Geometries;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

/// <summary>Stores a <see cref="GeoPoint"/> as a PostGIS point (x = lng, y = lat), like Geo does.</summary>
internal sealed class GeoPointConverter : ValueConverter<GeoPoint, Point>
{
    public GeoPointConverter()
        : base(point => new Point(point.Lng, point.Lat) { SRID = 4326 },
            point => GeoPoint.Create(point.Y, point.X).Value)
    {
    }
}

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property<uint>("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
        builder.Ignore(x => x.RestaurantLocation);
        builder.Property(x => x.Number).HasMaxLength(32).IsRequired();
        builder.HasIndex(x => x.Number).IsUnique();
        builder.Property(x => x.RestaurantName).HasMaxLength(80).IsRequired();
        builder.Property(x => x.RecipientName).HasMaxLength(60).IsRequired();
        builder.Property(x => x.RecipientPhone).HasMaxLength(16).IsRequired();
        builder.Property(x => x.RecipientMode).HasMaxLength(16).IsRequired();
        builder.Property(x => x.PayMethod).HasMaxLength(16).IsRequired();
        builder.Property(x => x.PromoCode).HasMaxLength(20);
        builder.Property(x => x.Fulfillment).HasMaxLength(16).HasDefaultValue(Order.Delivery);
        builder.Property(x => x.CourierMode).HasMaxLength(16);
        builder.Ignore(x => x.DeliveryFeeTo);
        builder.Property(x => x.PaymentStatus).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Note).HasMaxLength(300);
        builder.Property(x => x.CancelReasonId).HasMaxLength(64);
        builder.Property(x => x.NoCourierChoice).HasMaxLength(16);
        builder.Property(x => x.CancelText).HasMaxLength(300);
        builder.Property(x => x.RejectReasonId).HasMaxLength(64);
        builder.Property(x => x.RejectReasonLabel).HasMaxLength(120);
        builder.Property(x => x.CommissionPercent).HasPrecision(5, 2);
        builder.Property(x => x.CourierCommissionRate).HasPrecision(5, 2);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);

        builder.HasIndex(x => new { x.CustomerUserId, x.PlacedAt, x.Id }).IsDescending(false, true, true);
        builder.HasIndex(x => new { x.RestaurantId, x.Status, x.PlacedAt });
        builder.HasIndex(x => x.AcceptDeadline).HasFilter("status = 'Placed'");
        builder.HasIndex(x => x.PaymentDeadline).HasFilter("status = 'PendingPayment'");

        builder.OwnsOne(x => x.Address, address =>
        {
            address.Property(a => a.Title).HasMaxLength(40).IsRequired();
            address.Property(a => a.FullText).HasMaxLength(300).IsRequired();
            address.Property(a => a.Plate).HasMaxLength(20);
            address.Property(a => a.Unit).HasMaxLength(20);
            address.Property(a => a.Location).HasConversion<GeoPointConverter>().HasColumnType("geometry (point, 4326)");
        });

        builder.OwnsMany(x => x.Lines, lines =>
        {
            lines.ToTable("order_lines");
            lines.WithOwner().HasForeignKey("OrderId");
            lines.Property(l => l.Title).HasMaxLength(80).IsRequired();
            lines.Property(l => l.Options).HasColumnType("jsonb").HasConversion(
                options => JsonSerializer.Serialize(options, Json),
                json => (IReadOnlyList<OrderOption>)JsonSerializer.Deserialize<List<OrderOption>>(json, Json)!);
        });

        builder.OwnsMany(x => x.Events, events =>
        {
            events.ToTable("order_events");
            events.WithOwner().HasForeignKey(e => e.OrderId);
            events.HasKey(e => e.Id);
            events.Property(e => e.Id).ValueGeneratedNever();
            events.Property(e => e.Actor).HasMaxLength(16).IsRequired();
            events.Property(e => e.From).HasConversion<string>().HasMaxLength(32);
            events.Property(e => e.To).HasConversion<string>().HasMaxLength(32);
            events.Property(e => e.Data).HasColumnType("jsonb");
            events.HasIndex(e => e.OrderId);
        });
    }
}
