// B-11 stub: delete this pragma together with the NotImplementedException bodies.
#pragma warning disable CS9113
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Identity.Infrastructure.Otp;

/// <summary>
/// One conditional UPDATE ... RETURNING on its own context and connection, committed immediately:
/// attempts &lt; max, not consumed, not expired. Parallel guesses can never exceed the limit.
/// </summary>
public sealed class OtpAttemptGate(IDbContextFactory<IdentityDbContext> contexts) : IOtpAttemptGate
{
    public Task<bool> TryReserveAttemptAsync(Guid challengeId, DateTimeOffset now, CancellationToken ct)
        => throw new NotImplementedException("B-11");
}
