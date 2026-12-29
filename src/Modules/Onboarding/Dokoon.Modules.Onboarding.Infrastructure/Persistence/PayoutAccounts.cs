using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Onboarding.Application.Admin;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence;

/// <summary>See <see cref="IPayoutAccounts"/> and <see cref="IPayoutAccountStore"/>.</summary>
public sealed class PayoutAccounts(OnboardingDbContext db, IManagedRestaurantDirectory restaurants) : IPayoutAccounts, IPayoutAccountStore
{
    public async Task<PayoutPartner?> FindPartnerAsync(PayoutBeneficiaryKind kind, Guid id, CancellationToken ct)
        => kind switch
        {
            PayoutBeneficiaryKind.Restaurant => (await RestaurantAsync(id, ct))?.Partner,
            PayoutBeneficiaryKind.Courier => await db.Couriers.AsNoTracking().Where(row => row.Id == id && row.FleetId == null)
                .Select(row => new PayoutPartner(new PayoutBeneficiary(kind, row.UserId), row.Name, row.Sheba)).SingleOrDefaultAsync(ct),
            _ => await FleetAsync(id, ct),
        };

    public async Task<PayoutAccount?> FindCurrentAsync(PayoutBeneficiary beneficiary, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(beneficiary);
        var account = await db.PayoutAccounts.AsNoTracking()
            .Where(row => row.Kind == beneficiary.Kind && row.BeneficiaryId == beneficiary.Id)
            .OrderByDescending(row => row.VerifiedAt).ThenByDescending(row => row.Id).FirstOrDefaultAsync(ct);
        if (account is null)
        {
            return null;
        }

        Guid? owner;
        string? onFile;
        switch (beneficiary.Kind)
        {
            case PayoutBeneficiaryKind.Restaurant:
                if (await RestaurantAsync(beneficiary.Id, ct) is not { } restaurant)
                {
                    return null;
                }

                (owner, onFile) = (restaurant.Manager, restaurant.Partner.ShebaOnFile);
                break;
            case PayoutBeneficiaryKind.Courier:
                var courier = await db.Couriers.AsNoTracking().Where(row => row.UserId == beneficiary.Id && row.FleetId == null)
                    .Select(row => new { row.Sheba }).SingleOrDefaultAsync(ct);
                if (courier?.Sheba is null)
                {
                    return null;
                }

                (owner, onFile) = (beneficiary.Id, courier.Sheba);
                break;
            default:
                (owner, onFile) = (null, (await FleetAsync(beneficiary.Id, ct))?.ShebaOnFile);
                break;
        }

        if (onFile is not null && onFile != account.Sheba)
        {
            return null;
        }

        // Moving to another account and back still needs a new check.
        var kind = beneficiary.Kind == PayoutBeneficiaryKind.Restaurant ? DocumentOwner.Restaurant : DocumentOwner.Courier;
        var changed = owner is { } user && await db.ShebaChangeRequests.AnyAsync(row => row.UserId == user && row.Kind == kind
            && row.Status == ShebaChangeStatus.Approved && row.DecidedAt >= account.VerifiedAt, ct);
        return changed ? null : account;
    }

    public void Add(PayoutAccount account) => db.PayoutAccounts.Add(account);

    public async Task<Guid?> CurrentAsync(PayoutBeneficiary beneficiary, CancellationToken ct)
        => (await FindCurrentAsync(beneficiary, ct))?.Id;

    public async Task<IReadOnlyDictionary<Guid, PayoutAccountSummary>> SummariesAsync(IReadOnlyCollection<Guid> accountIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(accountIds);
        if (accountIds.Count == 0)
        {
            return new Dictionary<Guid, PayoutAccountSummary>();
        }

        var rows = await db.PayoutAccounts.AsNoTracking().Where(row => accountIds.Contains(row.Id))
            .Select(row => new { row.Id, row.HolderName, row.Sheba }).ToArrayAsync(ct);
        return rows.ToDictionary(row => row.Id, row => new PayoutAccountSummary(row.HolderName, IranianBanks.NameOf(row.Sheba),
            ShebaChangeRequest.Mask(row.Sheba) ?? string.Empty));
    }

    public Task<PayoutAccountDetails?> FindAsync(Guid accountId, CancellationToken ct)
        => db.PayoutAccounts.AsNoTracking().Where(row => row.Id == accountId)
            .Select(row => new PayoutAccountDetails(row.HolderName, row.Sheba)).SingleOrDefaultAsync(ct);

    private Task<PayoutPartner?> FleetAsync(Guid id, CancellationToken ct)
        => db.Fleets.AsNoTracking().Where(row => row.Id == id)
            .Select(row => new PayoutPartner(new PayoutBeneficiary(PayoutBeneficiaryKind.Fleet, row.Id), row.Name, row.Sheba))
            .SingleOrDefaultAsync(ct);

    private async Task<(Guid Manager, PayoutPartner Partner)?> RestaurantAsync(Guid restaurantId, CancellationToken ct)
    {
        if (await restaurants.FindManagerAsync(restaurantId, ct) is not { } managed)
        {
            return null;
        }

        var sheba = await db.RestaurantApplications.AsNoTracking().Where(row => row.ManagerUserId == managed.ManagerUserId)
            .Select(row => row.Sheba).SingleOrDefaultAsync(ct);
        return (managed.ManagerUserId, new PayoutPartner(new PayoutBeneficiary(PayoutBeneficiaryKind.Restaurant, restaurantId), managed.Name, sheba));
    }
}
