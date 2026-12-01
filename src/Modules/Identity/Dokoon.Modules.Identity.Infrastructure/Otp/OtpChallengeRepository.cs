// B-11 stub: delete this pragma together with the NotImplementedException bodies.
#pragma warning disable CS9113
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

public sealed class OtpChallengeRepository(IdentityDbContext db) : IOtpChallengeRepository
{
    public void Add(OtpChallenge challenge) => throw new NotImplementedException("B-11");
    public Task<OtpChallenge?> GetLatestActiveAsync(PhoneNumber phone, DateTimeOffset now, CancellationToken ct) => throw new NotImplementedException("B-11");
    public Task<OtpChallenge?> GetLatestAsync(PhoneNumber phone, CancellationToken ct) => throw new NotImplementedException("B-11");
    public Task<int> CountIssuedSinceAsync(PhoneNumber phone, DateTimeOffset since, CancellationToken ct) => throw new NotImplementedException("B-11");
    public Task<int> CountIssuedFromIpSinceAsync(string clientIp, DateTimeOffset since, CancellationToken ct) => throw new NotImplementedException("B-11");
    public Task<int> CountIssuedFromDeviceSinceAsync(string deviceId, DateTimeOffset since, CancellationToken ct) => throw new NotImplementedException("B-11");
}
