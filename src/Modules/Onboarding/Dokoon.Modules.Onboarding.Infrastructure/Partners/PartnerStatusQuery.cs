using Dokoon.Modules.Onboarding.Application.Registration;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Onboarding.Infrastructure.Partners;

/// <summary>
/// Answers the partner status Identity shows right after sign-in by running the same query the
/// registration status endpoint uses, so both can never disagree.
/// </summary>
public sealed class PartnerStatusQuery(ISender sender, Dokoon.Modules.Onboarding.Application.Abstractions.ICouriers couriers) : IPartnerStatusQuery
{
    public async Task<string> RestaurantStatusAsync(Guid userId, CancellationToken ct)
        => (await sender.Send(new GetRestaurantRegistrationStatusQuery(userId), ct)) switch
        {
            { IsSuccess: true } answer => answer.Value.Status,
            _ => "new",
        };

    public async Task<string> CourierStatusAsync(Guid userId, CancellationToken ct)
    {
        var courier = await couriers.FindAsync(userId, ct);
        if (courier is null)
        {
            return "new";
        }

        if (courier.FleetId is not null)
        {
            return courier.IsActiveInFleet ? "approved" : "suspended";
        }

        return courier.Status switch
        {
            Domain.CourierStatus.Pending => "pending",
            Domain.CourierStatus.Approved => "approved",
            Domain.CourierStatus.Rejected => "rejected",
            _ => "suspended",
        };
    }
}

/// <summary>See <see cref="IRestaurantPayoutInfo"/>: the masked account and whether a change waits for review.</summary>
public sealed class RestaurantPayoutInfo(OnboardingDbContext db) : IRestaurantPayoutInfo
{
    public async Task<PayoutInfo?> ForManagerAsync(Guid userId, CancellationToken ct)
    {
        var application = await db.RestaurantApplications.AsNoTracking()
            .SingleOrDefaultAsync(row => row.ManagerUserId == userId, ct);
        if (application is null)
        {
            return null;
        }

        var sheba = Sheba.Create(application.Sheba);
        return new PayoutInfo(sheba.IsSuccess ? sheba.Value.Masked : "IR00 **** **** **** **** ****", false);
    }
}
