using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Domain.Presence;

/// <summary>
/// One row per courier (the key is the user id): the online flag, the last reported position and the
/// job the courier is carrying. A courier with an active job may report a position while offline
/// (the app was closed), but may not go offline until the job is delivered.
/// </summary>
public sealed class CourierPresence : AggregateRoot<Guid>
{
    private CourierPresence() { }

    public Guid UserId => Id;
    public bool Online { get; private set; }
    public GeoPoint? Location { get; private set; }
    public DateTimeOffset? LocatedAt { get; private set; }
    public Guid? FleetId { get; private set; }
    public Guid? ActiveJobId { get; private set; }

    public static CourierPresence Create(Guid userId, Guid? fleetId) => new() { Id = userId, FleetId = fleetId };

    public Result GoOnline(DateTimeOffset now)
    {
        Online = true;
        return Result.Success();
    }

    public Result GoOffline(DateTimeOffset now)
    {
        if (ActiveJobId is not null)
        {
            return DispatchErrors.ActiveOrder;
        }

        Online = false;
        return Result.Success();
    }

    /// <summary>
    /// Stores the position unless a newer one is already there: a late packet never moves the courier
    /// backwards. Offline is allowed only while a job is active; a missing timestamp means server time.
    /// </summary>
    public Result Report(GeoPoint location, DateTimeOffset at, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(location);
        if (!Online && ActiveJobId is null)
        {
            return DispatchErrors.NotOnline;
        }

        var reportedAt = at == default ? now : at;
        if (LocatedAt is { } stored && reportedAt < stored)
        {
            return Result.Success();
        }

        Location = location;
        LocatedAt = reportedAt;
        return Result.Success();
    }

    public bool IsFresh(DateTimeOffset now, TimeSpan freshFor) => LocatedAt is { } at && now - at < freshFor;

    public void Occupy(Guid jobId) => ActiveJobId = jobId;

    public void Free() => ActiveJobId = null;
}
