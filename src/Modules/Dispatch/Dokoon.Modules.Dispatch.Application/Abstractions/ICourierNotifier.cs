// TDD skeleton (E7)
using Dokoon.Modules.Dispatch.Application.Offers;

namespace Dokoon.Modules.Dispatch.Application.Abstractions;


public interface ICourierNotifier
{
    Task OfferCreatedAsync(Guid courierUserId, OfferDto offer, CancellationToken ct);
    Task OfferRevokedAsync(Guid courierUserId, Guid offerId, string reason, CancellationToken ct);
    Task ActiveOrderChangedAsync(Guid courierUserId, string @event, object data, CancellationToken ct);
}
