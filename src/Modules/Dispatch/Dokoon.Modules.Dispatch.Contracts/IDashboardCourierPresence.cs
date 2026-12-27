namespace Dokoon.Modules.Dispatch.Contracts;

public interface IDashboardCourierPresence
{
    Task<int> OnlineAmongAsync(IReadOnlyList<Guid> approved, CancellationToken ct);
}
