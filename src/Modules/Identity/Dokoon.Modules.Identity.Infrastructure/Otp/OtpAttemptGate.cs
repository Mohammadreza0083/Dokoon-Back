using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>
/// One conditional UPDATE on its own context and connection, committed immediately:
/// attempts &lt; max, not consumed, not expired. Parallel guesses can never exceed the limit.
/// </summary>
public sealed class OtpAttemptGate(IDbContextFactory<IdentityDbContext> contexts) : IOtpAttemptGate
{
    public async Task<bool> TryReserveAttemptAsync(Guid challengeId, DateTimeOffset now, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var max = OtpPolicy.MaxAttempts;
        var at = now.ToUniversalTime();
        var rows = await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE identity.otp_challenges SET attempts = attempts + 1 WHERE id = {challengeId} AND attempts < {max} AND consumed_at IS NULL AND expires_at > {at}",
            ct);
        return rows == 1;
    }
}
