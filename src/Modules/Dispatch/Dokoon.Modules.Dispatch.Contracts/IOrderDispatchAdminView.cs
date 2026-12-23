using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Contracts;

public sealed record AdminDispatchFacts(int Attempts, bool Assigned, bool CustomerUnreachable);

public interface IOrderDispatchAdminView
{
    Task<IReadOnlyDictionary<Guid, AdminDispatchFacts>> GetAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct);
}

public sealed record ManualCourierAssignment(Guid UserId, string Name, string PhoneMasked);

/// <summary>Assigns an eligible courier in the same city as the specified Order.</summary>
public interface IOrderManualDispatch
{
    Task<Result<ManualCourierAssignment>> AssignAsync(Guid orderId, Guid cityId, Guid courierId, CancellationToken ct);
}
