// TDD skeleton (E5)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

public enum ShebaChangeStatus { Pending, Approved, Rejected }

public sealed class ShebaChangeRequest : AggregateRoot<Guid>
{
    private ShebaChangeRequest() { }

    public Guid UserId => throw new NotImplementedException();
    public DocumentOwner Kind => throw new NotImplementedException();
    public ShebaChangeStatus Status => throw new NotImplementedException();
    public DateTimeOffset RequestedAt => throw new NotImplementedException();
    public DateTimeOffset? DecidedAt => throw new NotImplementedException();

    public static Result<ShebaChangeRequest> Request(Guid userId, DocumentOwner kind, string currentSheba, string newSheba, bool hasPending, DateTimeOffset now)
        => throw new NotImplementedException();

    public Result Approve(RestaurantApplication restaurant, DateTimeOffset now) => throw new NotImplementedException();
    public Result Approve(Courier courier, DateTimeOffset now) => throw new NotImplementedException();
}
