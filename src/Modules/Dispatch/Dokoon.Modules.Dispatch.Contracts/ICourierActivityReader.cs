namespace Dokoon.Modules.Dispatch.Contracts;

public sealed record CourierActivity(bool Online, int DeliveriesToday, long Earned);

public interface ICourierActivityReader
{
    Task<IReadOnlyCollection<Guid>> OnlineCourierIdsAsync(CancellationToken ct);
    Task<CourierActivity> GetAsync(Guid courierUserId, DateTimeOffset through, CancellationToken ct);
}
