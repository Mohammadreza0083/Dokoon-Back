using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Application.Checkout;

public interface IOrderPausePolicy
{
    Task<string?> ActiveMessageAsync(Guid cityId, CancellationToken ct);

    /// <summary>Read the current policy and hold the shared city lock through placement commit.</summary>
    Task<string?> ActiveMessageForPlacementAsync(Guid cityId, CancellationToken ct);
}

internal static class OrderPauseErrors
{
    public static Error Paused(string message) => new("ORDERING_PAUSED", message, ErrorKind.Conflict);
}
