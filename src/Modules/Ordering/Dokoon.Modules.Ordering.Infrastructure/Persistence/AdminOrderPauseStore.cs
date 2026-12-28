using Dokoon.Modules.Ordering.Application.Admin;
using Dokoon.Modules.Ordering.Application.Checkout;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Ordering.Infrastructure.Persistence;

public sealed record OrderPauseRevision(Guid CityId, Guid ActorUserId, Guid RequestKey, DateTimeOffset At, string Reason,
    string? IpAddress, bool PreviousPaused, string PreviousMessage, DateTimeOffset? PreviousSince, bool Paused, string Message,
    DateTimeOffset? Since)
{
    public long Id { get; private set; }
}

public sealed class AdminOrderPauseStore(OrderingDbContext db) : IAdminOrderPauses, IOrderPausePolicy
{
    public async Task<IReadOnlyDictionary<Guid, CityOrderPause>> ReadAsync(IReadOnlyCollection<Guid> cityIds, CancellationToken ct)
    {
        if (cityIds.Count == 0) return new Dictionary<Guid, CityOrderPause>();

        var revisions = db.Set<OrderPauseRevision>().AsNoTracking();
        return await revisions.Where(row => cityIds.Contains(row.CityId) &&
                !revisions.Any(newer => newer.CityId == row.CityId && newer.Id > row.Id))
            .ToDictionaryAsync(row => row.CityId, State, ct);
    }

    public async Task<string?> ActiveMessageAsync(Guid cityId, CancellationToken ct)
        => await LatestAsync(cityId, ct) is { Paused: true } state ? state.Message : null;

    public async Task<string?> ActiveMessageForPlacementAsync(Guid cityId, CancellationToken ct)
    {
        // Orders in this city may commit concurrently, but a pause waits for earlier placements and blocks later ones.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock_shared(hashtextextended({LockKey(cityId)}, 0))", ct);
        return await ActiveMessageAsync(cityId, ct);
    }

    public async Task<Result<CityOrderPause>> ChangeAsync(CityOrderPauseChange change, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(change);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({LockKey(change.CityId)}, 0))", ct);

        var repeated = await db.Set<OrderPauseRevision>().AsNoTracking().SingleOrDefaultAsync(row => row.CityId == change.CityId &&
            row.ActorUserId == change.ActorUserId && row.RequestKey == change.RequestKey, ct);
        if (repeated is not null)
        {
            // This audit row is committed with the policy, even if the HTTP replay cache did not save its response.
            return repeated.Paused == change.Paused && repeated.Message == change.Message && repeated.Reason == change.Reason
                ? State(repeated) : CommonErrors.Conflict;
        }

        var previous = await LatestAsync(change.CityId, ct) ?? CityOrderPause.Default;
        var since = change.Paused ? previous.Since ?? change.At : (DateTimeOffset?)null;
        var revision = new OrderPauseRevision(change.CityId, change.ActorUserId, change.RequestKey, change.At, change.Reason,
            change.IpAddress, previous.Paused, previous.Message, previous.Since, change.Paused, change.Message, since);
        db.Set<OrderPauseRevision>().Add(revision);
        return State(revision);
    }

    private Task<CityOrderPause?> LatestAsync(Guid cityId, CancellationToken ct)
        => db.Set<OrderPauseRevision>().AsNoTracking().Where(row => row.CityId == cityId).OrderByDescending(row => row.Id)
            .Select(row => new CityOrderPause(row.Paused, row.Message, row.Since)).FirstOrDefaultAsync(ct);

    private static CityOrderPause State(OrderPauseRevision row) => new(row.Paused, row.Message, row.Since);

    private static string LockKey(Guid cityId) => $"ordering:pause:{cityId:N}";
}

internal sealed class OrderPauseRevisionConfiguration : IEntityTypeConfiguration<OrderPauseRevision>
{
    public void Configure(EntityTypeBuilder<OrderPauseRevision> builder)
    {
        builder.ToTable("order_pause_revisions");
        builder.HasKey(revision => revision.Id);
        builder.Property(revision => revision.Id).UseIdentityAlwaysColumn();
        builder.Property(revision => revision.Reason).HasMaxLength(500);
        builder.Property(revision => revision.IpAddress).HasMaxLength(64);
        builder.Property(revision => revision.PreviousMessage).HasMaxLength(200);
        builder.Property(revision => revision.Message).HasMaxLength(200);
        builder.HasIndex(revision => new { revision.CityId, revision.Id });
        builder.HasIndex(revision => new { revision.CityId, revision.ActorUserId, revision.RequestKey }).IsUnique();
    }
}
