using Dokoon.Modules.Promotions.Application.Admin;
using Dokoon.Modules.Promotions.Domain.Campaigns;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Promotions.Infrastructure.Persistence;

public sealed class AdminBannerStore(PromotionsDbContext db) : IAdminBannerStore
{
    public async Task<IReadOnlyList<Banner>> ListAsync(Guid? cityId, CancellationToken ct)
    {
        var rows = db.Set<Banner>().AsNoTracking();
        if (cityId is { } city)
        {
            rows = rows.Where(row => row.CityId == city);
        }

        return await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).ToArrayAsync(ct);
    }

    public async Task<Banner?> LockAsync(Guid id, Guid? cityId, CancellationToken ct)
    {
        var rows = db.Set<Banner>();
        var scoped = cityId is { } city
            ? rows.FromSql($"SELECT * FROM promotions.banners WHERE id = {id} AND city_id = {city} FOR UPDATE")
            : rows.FromSql($"SELECT * FROM promotions.banners WHERE id = {id} FOR UPDATE");
        return (await scoped.ToListAsync(ct)).SingleOrDefault();
    }

    public Task<bool> IsVisibleAsync(Guid id, Guid? cityId, CancellationToken ct)
        => db.Set<Banner>().AnyAsync(banner => banner.Id == id && (cityId == null || banner.CityId == cityId), ct);

    public void Add(Banner banner) => db.Set<Banner>().Add(banner);
}

internal sealed class BannerConfiguration : IEntityTypeConfiguration<Banner>
{
    public void Configure(EntityTypeBuilder<Banner> builder)
    {
        builder.ToTable("banners");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.Title).HasMaxLength(60);
        builder.Property(row => row.Kind).HasMaxLength(5);
        builder.Property(row => row.CityName).HasMaxLength(120);
        builder.Property(row => row.ImageUrl).HasMaxLength(2048);
        builder.Property(row => row.DestinationKind).HasMaxLength(6);
        builder.Property(row => row.DestinationId).HasMaxLength(64);
        builder.Property(row => row.DestinationName).HasMaxLength(120);
        builder.HasIndex(row => new { row.CityId, row.CreatedAt, row.Id });
    }
}
