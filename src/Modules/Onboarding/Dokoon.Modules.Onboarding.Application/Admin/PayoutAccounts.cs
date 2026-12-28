using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Admin;

public sealed record PayoutAccountDto(string Kind, Guid Id, string Name, string? ShebaMasked, string Bank, bool Verified,
    string? HolderName, DateTimeOffset? VerifiedAt);

public sealed record PayoutShebaDto(string Value)
{
    public override string ToString() => nameof(PayoutShebaDto);
}

public sealed record VerifyPayoutAccountInput(string? Sheba, string? HolderName, string? Reason, string? Password)
{
    public override string ToString() => nameof(VerifyPayoutAccountInput);
}

public sealed record GetPayoutAccountQuery(Guid ActorUserId, string Kind, Guid Id) : IQuery<Result<PayoutAccountDto>>, IAdminRequest
{
    public string Permission => RegistrationAdminPolicy.Review;
}

/// <summary>Shows the account on file in full, so the admin can ask the bank who holds it. Every use is audited.</summary>
public sealed record RevealPayoutShebaCommand(Guid ActorUserId, string Kind, Guid Id) : ICommand<Result<PayoutShebaDto>>, IAdminRequest
{
    public string Permission => RegistrationAdminPolicy.Review;
}

public sealed record VerifyPayoutAccountCommand(Guid ActorUserId, string Kind, Guid Id, VerifyPayoutAccountInput Input)
    : ICommand<Result<PayoutAccountDto>>, IAdminRequest
{
    public string Permission => RegistrationAdminPolicy.Review;
    public override string ToString() => nameof(VerifyPayoutAccountCommand);
}

public static class PayoutAccountKinds
{
    /// <summary>The route uses the plural names of the admin lists.</summary>
    public static PayoutBeneficiaryKind? Parse(string? kind) => kind switch
    {
        "restaurants" => PayoutBeneficiaryKind.Restaurant,
        "couriers" => PayoutBeneficiaryKind.Courier,
        "fleets" => PayoutBeneficiaryKind.Fleet,
        _ => null,
    };
}

public sealed class GetPayoutAccountQueryValidator : AbstractValidator<GetPayoutAccountQuery>
{
    public GetPayoutAccountQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Id).NotEmpty();
        RuleFor(query => query.Kind).Must(kind => PayoutAccountKinds.Parse(kind) is not null);
    }
}

public sealed class RevealPayoutShebaCommandValidator : AbstractValidator<RevealPayoutShebaCommand>
{
    public RevealPayoutShebaCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Kind).Must(kind => PayoutAccountKinds.Parse(kind) is not null);
    }
}

public sealed class VerifyPayoutAccountCommandValidator : AbstractValidator<VerifyPayoutAccountCommand>
{
    public VerifyPayoutAccountCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Kind).Must(kind => PayoutAccountKinds.Parse(kind) is not null);
        RuleFor(command => command.Input.Sheba).NotEmpty().MaximumLength(64);
        RuleFor(command => command.Input.HolderName).Must(name => name?.Trim().Length is >= 2 and <= PayoutAccount.HolderNameMaxLength);
        RuleFor(command => command.Input.Reason).Must(reason => reason?.Trim().Length is >= 10 and <= PayoutAccount.ReasonMaxLength);
        RuleFor(command => command.Input.Password).NotEmpty().MaximumLength(128);
    }
}

/// <summary>A partner to pay. The account is null for a fleet or a seeded restaurant that never registered one.</summary>
public sealed record PayoutPartner(PayoutBeneficiary Beneficiary, string Name, string? ShebaOnFile)
{
    public override string ToString() => nameof(PayoutPartner);
}

public interface IPayoutAccountStore
{
    /// <summary>Finds the partner by the ID its admin list shows; a fleet driver has no account of his own.</summary>
    Task<PayoutPartner?> FindPartnerAsync(PayoutBeneficiaryKind kind, Guid id, CancellationToken ct);

    Task<PayoutAccount?> FindCurrentAsync(PayoutBeneficiary beneficiary, CancellationToken ct);

    void Add(PayoutAccount account);
}

public sealed class PayoutAccountHandler(IAdminCityScope scopes, IAdminRiskConfirmation risk, IPayoutAccountStore store,
    IFleets fleets, IAdminAuditLog audit, TimeProvider clock)
    : IQueryHandler<GetPayoutAccountQuery, Result<PayoutAccountDto>>,
      ICommandHandler<RevealPayoutShebaCommand, Result<PayoutShebaDto>>,
      ICommandHandler<VerifyPayoutAccountCommand, Result<PayoutAccountDto>>
{
    private static readonly Error SuperOnly = new("FORBIDDEN_ROLE", "Only a super admin may review payout accounts.", ErrorKind.Forbidden);
    private static readonly Error NoAccount = new("PAYOUT_ACCOUNT_MISSING", "The partner has no bank account on file.", ErrorKind.Conflict);
    private static readonly Error Changed = new("PAYOUT_ACCOUNT_CHANGED",
        "The checked account is not the partner's current account.", ErrorKind.Conflict);

    public async ValueTask<Result<PayoutAccountDto>> Handle(GetPayoutAccountQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await IsSuperAsync(query.ActorUserId, cancellationToken))
        {
            return SuperOnly;
        }

        var partner = await store.FindPartnerAsync(PayoutAccountKinds.Parse(query.Kind)!.Value, query.Id, cancellationToken);
        return partner is null
            ? CommonErrors.NotFound
            : Map(query.Kind, query.Id, partner, await store.FindCurrentAsync(partner.Beneficiary, cancellationToken));
    }

    public async ValueTask<Result<PayoutShebaDto>> Handle(RevealPayoutShebaCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await IsSuperAsync(command.ActorUserId, cancellationToken))
        {
            return SuperOnly;
        }

        var partner = await store.FindPartnerAsync(PayoutAccountKinds.Parse(command.Kind)!.Value, command.Id, cancellationToken);
        if (partner is null)
        {
            return CommonErrors.NotFound;
        }

        if (partner.ShebaOnFile is not { Length: > 0 } sheba)
        {
            return NoAccount;
        }

        await audit.WriteAsync(command.ActorUserId, "payout.account.revealed", command.Id.ToString("D"), cancellationToken);
        return new PayoutShebaDto(sheba);
    }

    public async ValueTask<Result<PayoutAccountDto>> Handle(VerifyPayoutAccountCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await IsSuperAsync(command.ActorUserId, cancellationToken))
        {
            return SuperOnly;
        }

        var confirmed = await risk.VerifyAsync(command.ActorUserId, command.Input.Password!, cancellationToken);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        var sheba = Sheba.Create(command.Input.Sheba);
        if (sheba.IsFailure)
        {
            return sheba.Error;
        }

        var kind = PayoutAccountKinds.Parse(command.Kind)!.Value;
        if (await store.FindPartnerAsync(kind, command.Id, cancellationToken) is not { } partner)
        {
            return CommonErrors.NotFound;
        }

        // Restaurants and couriers change their own account with an SMS code; the admin only confirms it.
        if (kind != PayoutBeneficiaryKind.Fleet && partner.ShebaOnFile is { Length: > 0 } onFile && onFile != sheba.Value.Value)
        {
            return Changed;
        }

        // A fleet has no screen for its account, so the checked one becomes the account on file.
        if (kind == PayoutBeneficiaryKind.Fleet)
        {
            var fleet = await fleets.FindAsync(command.Id, cancellationToken);
            if (fleet is null)
            {
                return CommonErrors.NotFound;
            }

            fleet.SetSheba(sheba.Value);
        }

        var account = PayoutAccount.Verify(partner.Beneficiary, sheba.Value, command.Input.HolderName!, command.ActorUserId,
            command.Input.Reason!, clock.GetUtcNow());
        store.Add(account);
        await audit.WriteAsync(command.ActorUserId, "payout.account.verified", command.Id.ToString("D"), cancellationToken);
        return Map(command.Kind, command.Id, partner with { ShebaOnFile = account.Sheba }, account);
    }

    private async Task<bool> IsSuperAsync(Guid actor, CancellationToken ct)
        => await scopes.GetAsync(actor, ct) is { CityId: null };

    private static PayoutAccountDto Map(string kind, Guid id, PayoutPartner partner, PayoutAccount? account)
    {
        var sheba = account?.Sheba ?? partner.ShebaOnFile;
        return new PayoutAccountDto(kind, id, partner.Name, ShebaChangeRequest.Mask(sheba),
            sheba is null ? string.Empty : IranianBanks.NameOf(sheba), account is not null, account?.HolderName, account?.VerifiedAt);
    }
}
