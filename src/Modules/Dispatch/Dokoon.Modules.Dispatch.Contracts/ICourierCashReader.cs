namespace Dokoon.Modules.Dispatch.Contracts;

/// <summary>The cash collected on completed deliveries that has yet to be settled.</summary>
public interface ICourierCashReader
{
    Task<long> CashHeldAsync(Guid courierUserId, DateTimeOffset through, CancellationToken ct);
}
