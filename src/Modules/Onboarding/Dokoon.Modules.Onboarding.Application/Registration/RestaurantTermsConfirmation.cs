using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Application.Registration;

public interface IRestaurantTermsAcceptance
{
    Task RecordAsync(Guid managerUserId, string version, DateTimeOffset now, bool atRegistration, CancellationToken ct);
    Task<bool> HasAcceptedAsync(Guid managerUserId, string version, CancellationToken ct);
    Task<string?> RegistrationVersionAsync(Guid managerUserId, CancellationToken ct);
}

public sealed class RestaurantTermsConfirmation(IPartnerTerms terms, IManagedRestaurantDirectory restaurants,
    IRestaurantTermsAcceptance history, TimeProvider clock) : IRestaurantTermsConfirmation
{
    public async Task<Result> AcceptAsync(Guid managerUserId, string version, CancellationToken ct)
    {
        if (!await restaurants.HasActiveForManagerAsync(managerUserId, ct))
        {
            return CommonErrors.Forbidden;
        }

        var current = await terms.GetCurrentVersionAsync(ct);
        if (current is null || !string.Equals(current, version, StringComparison.Ordinal))
        {
            return new Error("TERMS_VERSION_MISMATCH", "Reload the current partner terms and accept that version.", ErrorKind.Conflict);
        }

        await history.RecordAsync(managerUserId, current, clock.GetUtcNow(), false, ct);
        return Result.Success();
    }

    public async Task<RestaurantTermsStatus> GetAsync(Guid managerUserId, CancellationToken ct)
    {
        var current = await terms.GetCurrentVersionAsync(ct);
        var accepted = current is not null && await history.HasAcceptedAsync(managerUserId, current, ct);
        return new RestaurantTermsStatus(accepted, current ?? string.Empty);
    }
}
