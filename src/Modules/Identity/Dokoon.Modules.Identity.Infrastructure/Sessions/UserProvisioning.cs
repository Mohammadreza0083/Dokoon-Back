using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

/// <summary>
/// See <see cref="IUserProvisioning"/>: finds or creates an active user for a normalized phone.
/// A deleted or banned number is never revived; the answer says nothing more.
/// </summary>
public sealed class UserProvisioning(IdentityDbContext db, TimeProvider clock) : IUserProvisioning
{
    public async Task<Result<Guid>> EnsureUserAsync(PhoneNumber phone, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(phone);
        var existing = await db.Users.FirstOrDefaultAsync(user => user.Phone == phone.Value, ct);
        if (existing is not null)
        {
            return existing.Status == UserStatus.Active ? existing.Id : ProvisioningErrors.PhoneUnavailable;
        }

        var user = User.Register(phone, clock.GetUtcNow());
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(ct);
            return user.Id;
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A concurrent request inserted the same phone first: read that row instead of failing.
            db.Entry(user).State = EntityState.Detached;
            var winner = await db.Users.AsNoTracking().SingleAsync(row => row.Phone == phone.Value, ct);
            return winner.Status == UserStatus.Active ? winner.Id : ProvisioningErrors.PhoneUnavailable;
        }
    }
}

/// <summary>
/// A fleet driver was deactivated: end only his courier-audience sessions. The customer session of
/// the same person stays usable (that is why SubjectSuspended is not used here).
/// </summary>
public sealed class CourierAccessRevokedConsumer(ISessionRevoker revoker, TimeProvider clock)
    : IIntegrationEventConsumer<CourierAccessRevoked>
{
    public async Task HandleAsync(CourierAccessRevoked integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        await revoker.RevokeAllForUserAudienceAsync(
            integrationEvent.UserId, Audience.Courier, "fleet-driver-deactivated", clock.GetUtcNow(), ct);
    }
}
