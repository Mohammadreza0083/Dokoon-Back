// TDD skeleton (E5)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

public enum FleetType { Taxi, MotorTeam }

public sealed class Fleet : AggregateRoot<Guid>
{
    private Fleet() { }

    public static Result<Fleet> Create(string name, FleetType type, Guid managerId, DateTimeOffset now)
        => throw new NotImplementedException();

    public Result<Courier> AddDriver(Guid userId, string name, VehicleType vehicleType, Courier? existing, int currentDriverCount, DateTimeOffset now)
        => throw new NotImplementedException();

    public void Suspend() => throw new NotImplementedException();
}
