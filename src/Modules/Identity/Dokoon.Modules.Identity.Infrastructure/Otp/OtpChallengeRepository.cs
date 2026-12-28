using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

public sealed class OtpChallengeRepository(IdentityDbContext db) : IOtpChallengeRepository, IAdminWebChallengeLookup
{
    public Task<string?> PhoneOfAsync(Guid challengeId, CancellationToken ct)
        => db.OtpChallenges.Where(c => c.Id == challengeId && c.Purpose == OtpPurpose.AdminWebLogin)
            .Select(c => c.Phone).SingleOrDefaultAsync(ct);

    public void Add(OtpChallenge challenge) => db.OtpChallenges.Add(challenge);

    public async Task LockPhoneForIssueAsync(PhoneNumber phone, CancellationToken ct)
        // Held until the surrounding transaction ends. Needs the command's transaction to be open.
        => await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"otp:" + phone.Value}, 0))", ct);

    public Task<OtpChallenge?> GetLatestActiveAsync(
        PhoneNumber phone, DateTimeOffset now, CancellationToken ct, OtpPurpose purpose = OtpPurpose.SignIn)
        => db.OtpChallenges
            .Where(c => c.Phone == phone.Value && c.Purpose == purpose && c.ConsumedAt == null && c.ExpiresAt > now)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);

    public Task<OtpChallenge?> GetLatestAsync(PhoneNumber phone, CancellationToken ct)
        => GetLatestAsync(phone, OtpPurpose.SignIn, ct);

    public Task<OtpChallenge?> GetLatestAsync(PhoneNumber phone, OtpPurpose purpose, CancellationToken ct)
        => db.OtpChallenges
            .AsNoTracking()
            .Where(c => c.Phone == phone.Value && c.Purpose == purpose && c.ExpiresAt > c.CreatedAt)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);

    public Task<OtpChallenge?> GetLatestForPurposeAsync(PhoneNumber phone, OtpPurpose purpose, CancellationToken ct)
        => db.OtpChallenges
            .Where(c => c.Phone == phone.Value && c.Purpose == purpose)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);

    public Task<int> CountIssuedSinceAsync(PhoneNumber phone, DateTimeOffset since, CancellationToken ct)
        => db.OtpChallenges.CountAsync(c => c.Phone == phone.Value && c.CreatedAt >= since, ct);

    public Task<int> CountIssuedFromIpSinceAsync(string clientIp, DateTimeOffset since, CancellationToken ct)
        => db.OtpChallenges.CountAsync(c => c.ClientIp == clientIp && c.CreatedAt >= since, ct);

    public Task<int> CountIssuedFromDeviceSinceAsync(string deviceId, DateTimeOffset since, CancellationToken ct)
        => db.OtpChallenges.CountAsync(c => c.DeviceId == deviceId && c.CreatedAt >= since, ct);
}
