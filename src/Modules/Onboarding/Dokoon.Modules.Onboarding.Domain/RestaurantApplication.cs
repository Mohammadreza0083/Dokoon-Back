// TDD skeleton (E5)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

public enum RestaurantApplicationStatus { Pending, Rejected, Active }

public sealed record RestaurantRegistration(string Name, string AddressText, double Lat, double Lng, Guid CityId, Sheba Sheba, bool AllowCash);

public sealed class RestaurantApplication : AggregateRoot<Guid>
{
    private RestaurantApplication() { }

    public Guid ManagerUserId => throw new NotImplementedException();
    public RestaurantApplicationStatus Status => throw new NotImplementedException();
    public string Name => throw new NotImplementedException();
    public string? RejectReason => throw new NotImplementedException();

    public static Result<RestaurantApplication> Submit(Guid managerUserId, RestaurantRegistration registration, DateTimeOffset now)
        => throw new NotImplementedException();

    public Result Resubmit(RestaurantRegistration registration, DateTimeOffset now) => throw new NotImplementedException();
    public Result Approve(DateTimeOffset now) => throw new NotImplementedException();
    public Result Reject(string reason, DateTimeOffset now) => throw new NotImplementedException();
}
