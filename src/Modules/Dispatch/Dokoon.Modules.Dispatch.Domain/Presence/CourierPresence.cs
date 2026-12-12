// TDD skeleton (E7)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Domain.Presence;


public sealed class CourierPresence : AggregateRoot<Guid>
{
    private CourierPresence() { }

    public Guid UserId => Id;
    public bool Online { get; private set; }
    public GeoPoint? Location { get; private set; }
    public DateTimeOffset? LocatedAt { get; private set; }
    public Guid? FleetId { get; private set; }
    public Guid? ActiveJobId { get; private set; }

    public static CourierPresence Create(Guid userId, Guid? fleetId) => throw new NotImplementedException();

    public Result GoOnline(DateTimeOffset now) => throw new NotImplementedException();

    public Result GoOffline(DateTimeOffset now) => throw new NotImplementedException();

    public Result Report(GeoPoint location, DateTimeOffset at, DateTimeOffset now) => throw new NotImplementedException();

    public bool IsFresh(DateTimeOffset now, TimeSpan freshFor) => throw new NotImplementedException();

    public void Occupy(Guid jobId) => throw new NotImplementedException();

    public void Free() => throw new NotImplementedException();
}
