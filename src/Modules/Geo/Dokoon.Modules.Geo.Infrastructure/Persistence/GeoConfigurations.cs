using System.Text.Json;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.Modules.Geo.Domain.Zones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Geo.Infrastructure.Persistence;

internal sealed class CityConfiguration : IEntityTypeConfiguration<City>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<City> builder)
    {
        builder.ToTable("cities");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Name).HasMaxLength(City.MaxNameLength).IsRequired();
        // geometry, not geography: zone checks are planar ST_Covers on 4326 and GIST works the same.
        builder.Property(x => x.Center).HasColumnType("geometry(Point,4326)").IsRequired();
        builder.Property(x => x.SupportPhone).HasMaxLength(11);
        builder.Property(x => x.OperatingHours).HasColumnType("jsonb").HasConversion(
            hours => JsonSerializer.Serialize(hours, Json),
            json => JsonSerializer.Deserialize<CityOperatingHours>(json, Json));
        builder.HasIndex(x => new { x.IsActive, x.SortOrder });
    }
}

internal sealed class ServiceZoneConfiguration : IEntityTypeConfiguration<ServiceZone>
{
    public void Configure(EntityTypeBuilder<ServiceZone> builder)
    {
        builder.ToTable("service_zones");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Name).HasMaxLength(ServiceZone.MaxNameLength).IsRequired();
        builder.Property(x => x.Area).HasColumnType("geometry(MultiPolygon,4326)").IsRequired();
        builder.HasIndex(x => x.Area).HasMethod("gist");
        builder.HasIndex(x => x.CityId);

        // Same schema, so a real foreign key is allowed (the no-FK rule is between schemas).
        builder.HasOne<City>().WithMany().HasForeignKey(x => x.CityId).OnDelete(DeleteBehavior.Restrict);
    }
}
