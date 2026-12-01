using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Domain.Otp;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Identity.Infrastructure.Persistence;

public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : ModuleDbContext(options, Schema)
{
    public new const string Schema = "identity";

    public DbSet<OtpChallenge> OtpChallenges => Set<OtpChallenge>();

    // B-11: add OtpChallengeConfiguration (table otp_challenges, indexes on phone/created_at,
    // client_ip/created_at, device_id/created_at) and the first migration "Identity_Initial".
}
