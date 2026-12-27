using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

/// <summary>One rating of a delivered order; the restaurant average is updated through OrderRated.</summary>
public sealed class OrderRatingEntry
{
    public Guid Id { get; init; }
    public Guid OrderId { get; init; }
    public Guid UserId { get; init; }
    public int RestaurantStars { get; init; }
    public int? CourierStars { get; init; }
    public string? Text { get; init; }
    public DateTimeOffset At { get; init; }
}

/// <summary>One complaint about an order, with the customer's own uploads.</summary>
public sealed class OrderReportEntry
{
    public Guid Id { get; init; }
    public Guid OrderId { get; init; }
    public Guid UserId { get; init; }
    public string TypeId { get; init; } = string.Empty;
    public string Text { get; init; } = string.Empty;
    public IReadOnlyList<Guid> PhotoUploadIds { get; init; } = [];
    public DateTimeOffset At { get; init; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public string? ResolutionReason { get; set; }
}

internal sealed class OrderRatingEntryConfiguration : IEntityTypeConfiguration<OrderRatingEntry>
{
    public void Configure(EntityTypeBuilder<OrderRatingEntry> builder)
    {
        builder.ToTable("order_ratings");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Text).HasMaxLength(500);
        builder.HasIndex(x => x.OrderId).IsUnique();
        builder.HasIndex(x => x.UserId);
    }
}

internal sealed class OrderReportEntryConfiguration : IEntityTypeConfiguration<OrderReportEntry>
{
    public void Configure(EntityTypeBuilder<OrderReportEntry> builder)
    {
        builder.ToTable("order_reports");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TypeId).HasMaxLength(32).IsRequired();
        builder.Property(x => x.ResolvedAt).IsConcurrencyToken();
        builder.Property(x => x.ResolutionReason).HasMaxLength(500);
        builder.HasIndex(x => new { x.At, x.Id });
        builder.Property(x => x.Text).HasMaxLength(500).IsRequired();
        builder.Property(x => x.PhotoUploadIds).HasColumnType("jsonb").HasConversion(
            ids => JsonSerializer.Serialize(ids, (JsonSerializerOptions?)null),
            json => JsonSerializer.Deserialize<List<Guid>>(json, (JsonSerializerOptions?)null)!);
        builder.HasIndex(x => x.OrderId);
    }
}
