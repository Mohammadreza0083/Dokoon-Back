using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Identity.Infrastructure.Persistence;

internal sealed class OtpChallengeConfiguration : IEntityTypeConfiguration<OtpChallenge>
{
    public void Configure(EntityTypeBuilder<OtpChallenge> builder)
    {
        builder.ToTable("otp_challenges");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Phone).HasMaxLength(16).IsRequired();
        builder.Property(x => x.CodeHash).HasMaxLength(128).IsRequired();
        builder.Property(x => x.ClientIp).HasMaxLength(45);
        builder.Property(x => x.DeviceId).HasMaxLength(128);
        // Old rows are sign-in challenges; a step-up code is a separate purpose with its own cooldown.
        builder.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(16).HasDefaultValue(OtpPurpose.SignIn);

        // Attempts are written by the attempt gate with its own UPDATE; the aggregate never saves them.
        builder.Property(x => x.Attempts).Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);

        // Two sign-ins racing on the same code: only the first UPDATE ... WHERE consumed_at IS NULL wins.
        builder.Property(x => x.ConsumedAt).IsConcurrencyToken();

        builder.HasIndex(x => new { x.Phone, x.CreatedAt });
        builder.HasIndex(x => new { x.ClientIp, x.CreatedAt });
        builder.HasIndex(x => new { x.DeviceId, x.CreatedAt });
    }
}
