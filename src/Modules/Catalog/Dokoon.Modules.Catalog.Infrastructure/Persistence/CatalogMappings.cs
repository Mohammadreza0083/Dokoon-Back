using System.Text.Json;
using Dokoon.Modules.Catalog.Domain.Cuisines;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Catalog.Infrastructure.Persistence;

internal sealed class RestaurantConfiguration : IEntityTypeConfiguration<Restaurant>
{
    public void Configure(EntityTypeBuilder<Restaurant> builder)
    {
        builder.ToTable("restaurants");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property<uint>("xmin").IsRowVersion();
        builder.Property(r => r.Name).HasMaxLength(Restaurant.NameMaxLength);
        builder.Property(r => r.Sub).HasMaxLength(Restaurant.SubMaxLength);
        builder.Property(r => r.SearchText).HasMaxLength(Restaurant.NameMaxLength + Restaurant.SubMaxLength + 1);
        builder.Property(r => r.AddressText).HasMaxLength(Restaurant.AddressMaxLength);
        builder.Property(r => r.Phone).HasMaxLength(32);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.DefaultCourier).HasMaxLength(16).HasDefaultValue("loghmechi");
        builder.Property(r => r.FallbackToLoghmechi).HasDefaultValue(true);
        builder.Property(r => r.CommissionPercent).HasPrecision(5, 2);
        builder.Property(r => r.CommissionRateOverride).HasPrecision(4, 1);
        builder.Ignore(r => r.Location);
        builder.Ignore(r => r.IsVisibleToCustomers);
        builder.Ignore(r => r.CuisineIds);
        builder.Ignore(r => r.Tags);
        builder.Property<string[]>("_tags").HasColumnName("tags").IsRequired();
        builder.Property(r => r.Schedule).HasColumnName("weekly_hours").HasColumnType("jsonb")
            .HasConversion(schedule => CatalogJson.WriteSchedule(schedule), json => CatalogJson.ReadSchedule(json));
        builder.HasMany(r => r.Cuisines).WithOne().HasForeignKey(c => c.RestaurantId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Cuisines).HasField("_cuisines").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(r => r.ManagerUserId).IsUnique().HasFilter("deleted_at IS NULL");
        builder.HasIndex(r => new { r.CityId, r.Rating, r.Id }).IsDescending(false, true, false).HasDatabaseName("ix_restaurants_city_rating");
        builder.HasIndex(r => r.SearchText).HasMethod("gin").HasOperators("gin_trgm_ops");
    }
}

internal sealed class CuisineConfiguration : IEntityTypeConfiguration<Cuisine>
{
    public void Configure(EntityTypeBuilder<Cuisine> builder)
    {
        builder.ToTable("cuisines");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Slug).HasMaxLength(64);
        builder.Property(c => c.Title).HasMaxLength(80);
        builder.HasIndex(c => c.Slug).IsUnique();
    }
}

internal sealed class RestaurantCuisineConfiguration : IEntityTypeConfiguration<RestaurantCuisine>
{
    public void Configure(EntityTypeBuilder<RestaurantCuisine> builder)
    {
        builder.ToTable("restaurant_cuisines");
        builder.HasKey(c => new { c.RestaurantId, c.CuisineId });
        builder.HasOne<Cuisine>().WithMany().HasForeignKey(c => c.CuisineId).OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(c => new { c.CuisineId, c.RestaurantId }).HasDatabaseName("ix_restaurant_cuisines_cuisine_id");
    }
}

internal sealed class MenuCategoryConfiguration : IEntityTypeConfiguration<MenuCategory>
{
    public void Configure(EntityTypeBuilder<MenuCategory> builder)
    {
        builder.ToTable("menu_categories");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Label).HasMaxLength(MenuCategory.LabelMaxLength);
        builder.HasOne<Restaurant>().WithMany().HasForeignKey(c => c.RestaurantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => new { c.RestaurantId, c.Sort, c.Id }).HasDatabaseName("ix_menu_categories_restaurant_sort");
    }
}

internal sealed class FoodConfiguration : IEntityTypeConfiguration<Food>
{
    public void Configure(EntityTypeBuilder<Food> builder)
    {
        builder.ToTable("foods");
        builder.Property(f => f.Id).ValueGeneratedNever();
        builder.Property(f => f.Name).HasMaxLength(Food.NameMaxLength);
        builder.Property(f => f.SearchText).HasMaxLength(Food.NameMaxLength);
        builder.Property(f => f.Description).HasMaxLength(Food.DescriptionMaxLength);
        builder.Property(f => f.PhotoStatus).HasConversion<string>().HasMaxLength(16);
        builder.Property(f => f.PhotoRejectReason).HasMaxLength(Food.RejectReasonMaxLength);
        builder.Ignore(f => f.Groups);
        builder.Ignore(f => f.IsDeleted);
        builder.Property<OptionGroup[]>("_groups").HasColumnName("option_groups").HasColumnType("jsonb").IsRequired()
            .HasConversion(groups => CatalogJson.WriteGroups(groups), json => CatalogJson.ReadGroups(json),
                new ValueComparer<OptionGroup[]>((a, b) => a != null && b != null && a.SequenceEqual(b),
                    groups => groups.Aggregate(0, (hash, group) => HashCode.Combine(hash, group)),
                    groups => groups.ToArray()));
        builder.OwnsOne(f => f.Discount, discount =>
        {
            discount.Property(d => d.Price).HasColumnName("discount_price");
            discount.Property(d => d.Label).HasConversion<string>().HasMaxLength(16).HasColumnName("discount_label");
            discount.Property(d => d.EndsAt).HasColumnName("discount_ends_at");
        });
        builder.HasOne<Restaurant>().WithMany().HasForeignKey(f => f.RestaurantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(f => new { f.RestaurantId, f.CategoryId, f.Id }).HasDatabaseName("ix_foods_restaurant_category");
        builder.HasIndex(f => f.SearchText).HasMethod("gin").HasOperators("gin_trgm_ops");
    }
}

internal static class CatalogJson
{
    public static string WriteSchedule(WeeklySchedule schedule) => JsonSerializer.Serialize(schedule.Days);

    public static WeeklySchedule ReadSchedule(string json)
        => WeeklySchedule.Create(JsonSerializer.Deserialize<DayHours[]>(json) ?? []).Value;

    public static string WriteGroups(OptionGroup[] groups)
        => JsonSerializer.Serialize(groups.Select(g => new StoredOptionGroup(g.Id, g.Title, g.Required, g.Max, g.Options)));

    public static OptionGroup[] ReadGroups(string json)
        => (JsonSerializer.Deserialize<StoredOptionGroup[]>(json) ?? [])
            .Select(g => OptionGroup.Restore(g.Id, g.Title, g.Required, g.Max, g.Options)).ToArray();

    private sealed record StoredOptionGroup(Guid Id, string Title, bool Required, int Max, IReadOnlyList<OptionItem> Options);
}
