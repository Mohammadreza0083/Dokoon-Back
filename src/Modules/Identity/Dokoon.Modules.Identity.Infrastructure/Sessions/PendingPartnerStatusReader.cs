using Dokoon.Modules.Identity.Application.Abstractions;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

/// <summary>
/// Stand-in until Onboarding (E5: B-28 restaurants, B-29 couriers) owns registration and answers
/// through its Contracts. Everybody is "pending" until then.
/// </summary>
internal sealed class PendingPartnerStatusReader : IPartnerStatusReader
{
    public Task<string> RestaurantStatusAsync(Guid userId, CancellationToken ct) => Task.FromResult(PartnerStatuses.Pending);

    public Task<string> CourierStatusAsync(Guid userId, CancellationToken ct) => Task.FromResult(PartnerStatuses.Pending);
}
