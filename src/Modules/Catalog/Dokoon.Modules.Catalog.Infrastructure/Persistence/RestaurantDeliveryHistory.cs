using System.Text.Json;
using Dokoon.Modules.Catalog.Application.Admin;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

public sealed record RestaurantDeliveryRevision(Guid Id, Guid RestaurantId, DateTimeOffset At, string AuditJson);

public sealed class RestaurantDeliveryHistory(CatalogDbContext db) : IRestaurantDeliveryHistory
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<RestaurantDeliveryChange>> ListAsync(Guid restaurantId, CancellationToken ct)
    {
        var rows = await db.Set<RestaurantDeliveryRevision>().AsNoTracking().Where(row => row.RestaurantId == restaurantId)
            .OrderByDescending(row => row.At).ThenByDescending(row => row.Id).Select(row => row.AuditJson).ToArrayAsync(ct);
        return rows.Select(json => JsonSerializer.Deserialize<RestaurantDeliveryChange>(json, Wire)
            ?? throw new InvalidOperationException("Missing restaurant delivery audit data.")).ToArray();
    }

    public void Add(Guid restaurantId, RestaurantDeliveryChange change)
        => db.Set<RestaurantDeliveryRevision>().Add(new RestaurantDeliveryRevision(change.Id, restaurantId, change.At,
            JsonSerializer.Serialize(change, Wire)));
}

internal sealed class RestaurantDeliveryRevisionConfiguration : IEntityTypeConfiguration<RestaurantDeliveryRevision>
{
    public void Configure(EntityTypeBuilder<RestaurantDeliveryRevision> builder)
    {
        builder.ToTable("restaurant_delivery_revisions");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.AuditJson).HasColumnType("jsonb");
        builder.HasIndex(row => new { row.RestaurantId, row.At, row.Id });
    }
}
