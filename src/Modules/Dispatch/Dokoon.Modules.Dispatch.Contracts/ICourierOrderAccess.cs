namespace Dokoon.Modules.Dispatch.Contracts;

public interface ICourierOrderAccess
{
    Task<bool> OwnsAsync(Guid orderId, Guid userId, CancellationToken ct);
}
