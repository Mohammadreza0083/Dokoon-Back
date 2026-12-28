using System.Text.Json;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Dispatch.Domain.Presence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using NetTopologySuite.Geometries;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

internal sealed class DispatchEnumConverter<TEnum>() : ValueConverter<TEnum, string>(
    value => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString()),
    value => Enum.Parse<TEnum>(value.Replace("_", string.Empty), true)) where TEnum : struct, Enum;

internal sealed class DeliveryJobConfiguration : IEntityTypeConfiguration<DeliveryJob>
{
    public void Configure(EntityTypeBuilder<DeliveryJob> builder)
    {
        builder.ToTable("delivery_jobs");
        builder.HasKey(job => job.Id);
        builder.Property(job => job.Id).ValueGeneratedNever();
        builder.Property(job => job.Status).HasConversion<DispatchEnumConverter<JobStatus>>().HasMaxLength(32);
        builder.Property(job => job.Stage).HasConversion<DispatchEnumConverter<DeliveryStage>>().HasMaxLength(32);
        builder.Property(job => job.OrderStatus).HasMaxLength(32);
        builder.Property(job => job.CustomerChoice).HasMaxLength(16);
        builder.Property(job => job.CommissionRate).HasPrecision(5, 2);
        builder.HasIndex(job => job.OrderId).IsUnique();
        builder.HasIndex(job => job.CourierUserId)
            .HasDatabaseName("ux_jobs_active_courier").IsUnique().HasFilter("status = 'assigned'");
        builder.HasIndex(job => new { job.Status, job.OpenedAt });
        builder.HasIndex(job => new { job.CourierUserId, job.DeliveredAt }).HasFilter("status = 'delivered'");
    }
}

internal sealed class DeliveryOfferConfiguration : IEntityTypeConfiguration<DeliveryOffer>
{
    public void Configure(EntityTypeBuilder<DeliveryOffer> builder)
    {
        builder.ToTable("delivery_offers");
        builder.HasKey(offer => offer.Id);
        builder.Property(offer => offer.Id).ValueGeneratedNever();
        builder.Property(offer => offer.Status).HasConversion<DispatchEnumConverter<OfferStatus>>().HasMaxLength(32);
        builder.HasOne(offer => offer.Job).WithMany(job => job.Offers).HasForeignKey(offer => offer.JobId);
        builder.HasIndex(offer => new { offer.JobId, offer.CourierUserId, offer.Wave }).IsUnique();
        builder.HasIndex(offer => new { offer.CourierUserId, offer.Status, offer.ExpiresAt });
    }
}

internal sealed class DeliveryIssueConfiguration : IEntityTypeConfiguration<DeliveryIssue>
{
    public void Configure(EntityTypeBuilder<DeliveryIssue> builder)
    {
        builder.ToTable("delivery_issues");
        builder.HasKey(issue => issue.Id);
        builder.Property(issue => issue.Id).ValueGeneratedNever();
        builder.Property(issue => issue.Kind).HasMaxLength(32);
        builder.Property(issue => issue.Reason).HasMaxLength(300);
        builder.HasOne<DeliveryJob>().WithMany().HasForeignKey(issue => issue.JobId);
        builder.HasIndex(issue => new { issue.JobId, issue.Kind, issue.CreatedAt });
    }
}

internal sealed class CourierPresenceConfiguration : IEntityTypeConfiguration<CourierPresence>
{
    public void Configure(EntityTypeBuilder<CourierPresence> builder)
    {
        builder.ToTable("courier_presence");
        builder.HasKey(presence => presence.Id);
        builder.Property(presence => presence.Id).HasColumnName("user_id").ValueGeneratedNever();
        builder.Property(presence => presence.Location)
            .HasConversion(point => new Point(point!.Lng, point.Lat) { SRID = 4326 },
                point => GeoPoint.Create(point.Y, point.X).Value)
            .HasColumnType("geography (point, 4326)");
        builder.HasIndex(presence => presence.Location).HasMethod("gist");
    }
}
