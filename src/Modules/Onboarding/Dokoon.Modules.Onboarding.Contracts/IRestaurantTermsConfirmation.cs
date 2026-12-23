using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Contracts;

public sealed record RestaurantTermsStatus(bool Accepted, string Version);

public interface IRestaurantTermsConfirmation
{
    Task<Result> AcceptAsync(Guid managerUserId, string version, CancellationToken ct);
    Task<RestaurantTermsStatus> GetAsync(Guid managerUserId, CancellationToken ct);
}
