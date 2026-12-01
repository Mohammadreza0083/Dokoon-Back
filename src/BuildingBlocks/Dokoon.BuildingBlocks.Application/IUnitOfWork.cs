namespace Dokoon.BuildingBlocks.Application;

/// <summary>One per module, registered keyed by the module name.</summary>
public interface IUnitOfWork
{
    Task BeginAsync(CancellationToken ct);
    Task CommitAsync(CancellationToken ct);
    Task RollbackAsync(CancellationToken ct);
}
