using Dokoon.Modules.Media.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Media.Infrastructure.Persistence;

internal sealed class UploadConfiguration : IEntityTypeConfiguration<Upload>
{
    public void Configure(EntityTypeBuilder<Upload> builder)
    {
        builder.ToTable("uploads");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Format).HasConversion<string>().HasMaxLength(8);
        builder.Property(x => x.StorageKey).HasMaxLength(128).IsRequired();
        builder.Property(x => x.PublicImageKey).HasMaxLength(32);
        builder.HasIndex(x => x.StorageKey).IsUnique();
        builder.HasIndex(x => new { x.OwnerId, x.CreatedAt });
    }
}
