// TDD skeleton (E7)
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Application.Offers;

namespace Dokoon.Modules.Dispatch.Infrastructure;


public sealed class CourierRealtimeNotifier : ICourierNotifier
{
    public Task OfferCreatedAsync(Guid courierUserId, OfferDto offer, CancellationToken ct) => throw new NotImplementedException();

    public Task OfferRevokedAsync(Guid courierUserId, Guid offerId, string reason, CancellationToken ct)
        => throw new NotImplementedException();

    public Task ActiveOrderChangedAsync(Guid courierUserId, string @event, object data, CancellationToken ct)
        => throw new NotImplementedException();
}
