using Dokoon.Modules.Onboarding.Contracts;

namespace Dokoon.Modules.Onboarding.Infrastructure.Partners;

/// <summary>
/// Answers the partner status Identity shows right after sign-in. The persisted models arrive
/// with restaurant (B-28) and courier (B-29) registration; until then every user is "new".
/// </summary>
public sealed class PartnerStatusQuery : IPartnerStatusQuery
{
    public const string New = "new";

    public Task<string> RestaurantStatusAsync(Guid userId, CancellationToken ct) => Task.FromResult(New);

    public Task<string> CourierStatusAsync(Guid userId, CancellationToken ct) => Task.FromResult(New);
}
