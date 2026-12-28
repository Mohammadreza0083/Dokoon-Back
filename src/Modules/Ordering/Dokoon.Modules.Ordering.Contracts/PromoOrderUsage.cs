namespace Dokoon.Modules.Ordering.Contracts;

public sealed record PromoOrderUsageRow(Guid OrderId, string OrderNumber, string CustomerMasked, long Amount, DateTimeOffset At);
public sealed record PromoOrderUsagePage(IReadOnlyList<PromoOrderUsageRow> Items, int Total);

/// <summary>Reads committed orders that still carry the applied promotion, scoped before counting or paging.</summary>
public interface IPromoOrderUsage
{
    Task<PromoOrderUsagePage> ListAsync(Guid promoId, Guid? cityId, int skip, int take, CancellationToken ct);
}
