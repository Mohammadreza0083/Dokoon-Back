using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Identity.Infrastructure.Persistence;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Phone).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Ignore(x => x.IsActive);

        // One live person per number: parallel first sign-ins cannot create two. A deleted user keeps the
        // number on the row (audit) but leaves it free for the next sign-up (E3 T1).
        builder.HasIndex(x => x.Phone).IsUnique().HasFilter("status <> 'Deleted'");
    }
}

internal sealed class SessionConfiguration : IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> builder)
    {
        builder.ToTable("sessions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Audience)
            .HasConversion(a => a.ToClaim(), s => ParseAudience(s))
            .HasMaxLength(16);

        // Keyed hashes (43 characters of base64url), never the tokens themselves.
        builder.Property(x => x.AccessTokenHash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.RefreshTokenHash).HasMaxLength(64).IsRequired();
        builder.Property(x => x.RevokeReason).HasMaxLength(64);
        builder.Property(x => x.DeviceId).HasMaxLength(128);

        builder.HasIndex(x => x.AccessTokenHash).IsUnique();
        builder.HasIndex(x => x.RefreshTokenHash).IsUnique();
        builder.HasIndex(x => x.FamilyId);
        builder.HasIndex(x => x.UserId);
    }

    private static Audience ParseAudience(string value)
        => AudienceNames.TryParse(value, out var audience)
            ? audience
            : throw new InvalidOperationException("The stored audience is not a known audience.");
}
