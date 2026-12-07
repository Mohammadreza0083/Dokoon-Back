using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Domain;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Me;

public sealed class GetMeQueryHandler(ICustomerProfileRepository profiles, IUserDirectory users, ICustomerActivity activity)
    : IQueryHandler<GetMeQuery, Result<MeDto>>
{
    public async ValueTask<Result<MeDto>> Handle(GetMeQuery query, CancellationToken cancellationToken)
    {
        var phone = await users.PhoneOfAsync(query.UserId, cancellationToken);
        if (phone is null)
        {
            return CustomerErrors.AccountDeleted;
        }

        var profile = await profiles.GetOrCreateAsync(query.UserId, cancellationToken);
        return profile.IsDeleted
            ? CustomerErrors.AccountDeleted
            : await MeView.CreateAsync(profile, phone, activity, cancellationToken);
    }
}

public sealed class UpdateMeCommandHandler(
    ICustomerProfileRepository profiles, IUserDirectory users, ICityDirectory cities, ICustomerActivity activity)
    : ICommandHandler<UpdateMeCommand, Result<MeDto>>
{
    public async ValueTask<Result<MeDto>> Handle(UpdateMeCommand command, CancellationToken cancellationToken)
    {
        var phone = await users.PhoneOfAsync(command.UserId, cancellationToken);
        if (phone is null)
        {
            return CustomerErrors.AccountDeleted;
        }

        var profile = await profiles.GetOrCreateAsync(command.UserId, cancellationToken);
        if (profile.IsDeleted)
        {
            return CustomerErrors.AccountDeleted;
        }

        if (command.CityId is { } city && !await cities.IsActiveAsync(city, cancellationToken))
        {
            return CustomerErrors.CityUnknown;
        }

        if (command.ReferralCode is { } referral)
        {
            var code = referral.ToUpperInvariant();
            if (string.Equals(code, profile.ReferralCode, StringComparison.Ordinal) ||
                !await profiles.ReferralCodeExistsAsync(code, cancellationToken))
            {
                return CustomerErrors.ReferralInvalid;
            }

            var ordered = await activity.HasOrderedAsync(command.UserId, cancellationToken);
            var referred = profile.UseReferral(code, ordered);
            if (referred.IsFailure)
            {
                return referred.Error;
            }
        }

        if (command.Name is { } name)
        {
            var renamed = profile.Rename(name);
            if (renamed.IsFailure)
            {
                return renamed.Error;
            }
        }

        if (command.CityId is { } activeCity)
        {
            profile.MoveTo(activeCity);
        }

        return await MeView.CreateAsync(profile, phone, activity, cancellationToken);
    }
}

public sealed class DeleteAccountCommandHandler(ICustomerProfileRepository profiles, TimeProvider clock)
    : ICommandHandler<DeleteAccountCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteAccountCommand command, CancellationToken cancellationToken)
    {
        var profile = await profiles.GetOrCreateAsync(command.UserId, cancellationToken);
        profile.Delete(clock.GetUtcNow());
        return Result.Success();
    }
}

internal static class MeView
{
    public static async Task<MeDto> CreateAsync(CustomerProfile profile, string phone, ICustomerActivity activity, CancellationToken ct)
        => new(profile.Id, phone, profile.Name, profile.CityId,
            await activity.UnreadNotificationsAsync(profile.Id, ct), await activity.ActiveOrdersAsync(profile.Id, ct));
}
