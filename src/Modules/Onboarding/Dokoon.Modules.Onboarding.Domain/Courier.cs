// TDD skeleton (E5)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

public enum CourierStatus { Pending, Approved, Rejected, Suspended }
public enum VehicleType { Motorcycle, Car }

public sealed record IndependentCourierRegistration(string Name, NationalId NationalId, string Plate, VehicleType VehicleType, Sheba Sheba);

public sealed class Courier : AggregateRoot<Guid>
{
    private Courier() { }

    public Guid UserId => throw new NotImplementedException();
    public Guid? FleetId => throw new NotImplementedException();
    public CourierStatus Status => throw new NotImplementedException();
    public string? Plate => throw new NotImplementedException();
    public VehicleType VehicleType => throw new NotImplementedException();

    public static Result<Courier> RegisterIndependent(Guid userId, IndependentCourierRegistration registration, DateTimeOffset now)
        => throw new NotImplementedException();

    public Result Reregister(IndependentCourierRegistration registration, DateTimeOffset now) => throw new NotImplementedException();
    public Result Reject(string reason, DateTimeOffset now) => throw new NotImplementedException();
    public Result Approve(DateTimeOffset now) => throw new NotImplementedException();
}
