// TDD skeleton (E5)
namespace Dokoon.Modules.Onboarding.Contracts;

public interface IPartnerStatusQuery
{
    Task<string> RestaurantStatusAsync(Guid userId, CancellationToken ct);
    Task<string> CourierStatusAsync(Guid userId, CancellationToken ct);
}
