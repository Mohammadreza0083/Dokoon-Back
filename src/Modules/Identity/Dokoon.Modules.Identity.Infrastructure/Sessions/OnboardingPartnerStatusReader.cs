using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Onboarding.Contracts;

namespace Dokoon.Modules.Identity.Infrastructure.Sessions;

/// <summary>
/// The real partner status: Identity only asks Onboarding through its Contracts, so the
/// registration lifecycle stays in one module.
/// </summary>
internal sealed class OnboardingPartnerStatusReader(IPartnerStatusQuery statuses) : IPartnerStatusReader
{
    public Task<string> RestaurantStatusAsync(Guid userId, CancellationToken ct)
        => statuses.RestaurantStatusAsync(userId, ct);

    public Task<string> CourierStatusAsync(Guid userId, CancellationToken ct)
        => statuses.CourierStatusAsync(userId, ct);
}
