using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

/// <summary>Who saved a settings revision, when and why.</summary>
public sealed record SettingsChange(Guid ActorUserId, DateTimeOffset At, string Reason, string? IpAddress);

public interface IFinanceSettingsStore
{
    /// <summary>Serializes settings writers until the current transaction ends.</summary>
    Task LockAsync(CancellationToken ct);
    void Append(GlobalFinancePolicy before, GlobalFinancePolicy after, SettingsChange change);
    void Append(FaultCostPolicy before, FaultCostPolicy after, SettingsChange change);
}

public sealed record FinanceSettingsInput(decimal? DefaultCommissionRate,
    [property: JsonRequired] long? DefaultDebtCap, int? DebtWarnPercent,
    [property: JsonRequired] OwnCourierLimitsInput? OwnCourierLimits, IReadOnlyList<CourierFeeTierInput?>? CourierFeeTiers,
    string? Reason, string? Password, decimal? CourierCommissionRate = null)
{
    public override string ToString() => nameof(FinanceSettingsInput);
}

public sealed record OwnCourierLimitsInput(long? MaxFee, double? MaxRadiusKm);

public sealed record CourierFeeTierInput([property: JsonRequired] double? UpToKm, long? Fee);

public sealed record GetAdminFinanceSettings(Guid ActorUserId) : IQuery<Result<GlobalFinancePolicy>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed record CheckAdminFinanceSettingsScope(Guid ActorUserId) : IQuery<Result<string>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed record UpdateAdminFinanceSettings(Guid ActorUserId, FinanceSettingsInput Input, string? RemoteIpAddress)
    : ICommand<Result<GlobalFinancePolicy>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
    public override string ToString() => nameof(UpdateAdminFinanceSettings);
}

public sealed class GetAdminFinanceSettingsValidator : AbstractValidator<GetAdminFinanceSettings>
{
    public GetAdminFinanceSettingsValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class CheckAdminFinanceSettingsScopeValidator : AbstractValidator<CheckAdminFinanceSettingsScope>
{
    public CheckAdminFinanceSettingsScopeValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class UpdateAdminFinanceSettingsValidator : AbstractValidator<UpdateAdminFinanceSettings>
{
    public UpdateAdminFinanceSettingsValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Input.DefaultCommissionRate).Must(rate => rate is >= 0 and <= 100 && IsStoredPrecision(rate.Value))
            .WithMessage("The commission rate must be between 0 and 100, to two decimal places.");
        RuleFor(command => command.Input.CourierCommissionRate).Must(rate => rate is null || rate is >= 0 and <= 100 && IsStoredPrecision(rate.Value))
            .WithMessage("The courier commission rate must be between 0 and 100, to two decimal places.");
        RuleFor(command => command.Input.DefaultDebtCap).GreaterThanOrEqualTo(0);
        RuleFor(command => command.Input.DebtWarnPercent).NotNull().InclusiveBetween(1, 100);
        RuleFor(command => command.Input.OwnCourierLimits).Must(limits => limits is null || ValidOwnCourier(limits))
            .WithMessage("Own courier limits require a nonnegative fee and a finite positive radius.");
        RuleFor(command => command.Input.CourierFeeTiers).Must(ValidFeeTiers)
            .WithMessage("Use up to 12 sorted distance tiers with nonnegative fees and one final open tier.");
        RuleFor(command => command.Input.Reason).Must(reason => reason?.Trim().Length is >= 10 and <= 500);
        RuleFor(command => command.Input.Password).NotEmpty().MaximumLength(128);
        RuleFor(command => command.RemoteIpAddress).MaximumLength(64);
    }

    private static bool IsStoredPrecision(decimal rate) => decimal.Round(rate, 2) == rate;

    private static bool ValidOwnCourier(OwnCourierLimitsInput limits)
        => limits.MaxFee is >= 0 && limits.MaxRadiusKm is { } radius && double.IsFinite(radius) && radius > 0;

    private static bool ValidFeeTiers(IReadOnlyList<CourierFeeTierInput?>? tiers)
    {
        if (tiers is null) return true;
        if (tiers.Count > 12) return false;

        var previous = 0d;
        for (var index = 0; index < tiers.Count; index++)
        {
            if (tiers[index] is not { Fee: >= 0 and <= 1_000_000 } tier) return false;
            if (index == tiers.Count - 1) return tier.UpToKm is null;
            if (tier.UpToKm is not { } distance || !double.IsFinite(distance) || distance <= previous || distance > 100) return false;
            previous = distance;
        }

        return true;
    }
}

public sealed class AdminFinanceSettingsHandler(IAdminCityScope scopes, IAdminRiskConfirmation confirmation,
    IGlobalFinancePolicy policy, IFinanceSettingsStore store, IAdminAuditLog audit, TimeProvider clock)
    : IQueryHandler<GetAdminFinanceSettings, Result<GlobalFinancePolicy>>,
        IQueryHandler<CheckAdminFinanceSettingsScope, Result<string>>,
        ICommandHandler<UpdateAdminFinanceSettings, Result<GlobalFinancePolicy>>
{
    private static readonly Error ForbiddenRole = new("FORBIDDEN_ROLE",
        "Only a global administrator can manage finance settings.", ErrorKind.Forbidden);

    public async ValueTask<Result<GlobalFinancePolicy>> Handle(GetAdminFinanceSettings query, CancellationToken cancellationToken)
        => await IsGlobalAsync(query.ActorUserId, cancellationToken) ? await policy.ReadAsync(cancellationToken) : ForbiddenRole;

    public async ValueTask<Result<string>> Handle(CheckAdminFinanceSettingsScope query, CancellationToken cancellationToken)
        => await IsGlobalAsync(query.ActorUserId, cancellationToken) ? "global" : ForbiddenRole;

    public async ValueTask<Result<GlobalFinancePolicy>> Handle(UpdateAdminFinanceSettings command, CancellationToken cancellationToken)
    {
        if (!await IsGlobalAsync(command.ActorUserId, cancellationToken))
        {
            return ForbiddenRole;
        }

        var input = command.Input;
        var confirmed = await confirmation.VerifyAsync(command.ActorUserId, input.Password!, cancellationToken);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        await store.LockAsync(cancellationToken);
        var before = await policy.ReadAsync(cancellationToken);
        var limits = input.OwnCourierLimits is { } ownLimits
            ? new OwnCourierLimits(ownLimits.MaxFee!.Value, ownLimits.MaxRadiusKm!.Value) : null;
        // The contract makes the tiers optional: an omitted list keeps the saved one, an empty list clears it.
        var tiers = input.CourierFeeTiers?.Select(tier => new CourierFeeTier(tier!.UpToKm, tier.Fee!.Value)).ToArray()
            ?? before.CourierFeeTiers;
        var after = new GlobalFinancePolicy(input.DefaultCommissionRate!.Value, input.DefaultDebtCap,
            input.DebtWarnPercent!.Value, limits, tiers, input.CourierCommissionRate ?? before.CourierCommissionRate);
        store.Append(before, after, new SettingsChange(command.ActorUserId, clock.GetUtcNow(), input.Reason!.Trim(),
            command.RemoteIpAddress));
        await audit.WriteAsync(command.ActorUserId, "finance.settings.updated", "global", cancellationToken);
        return after;
    }

    private async Task<bool> IsGlobalAsync(Guid actorUserId, CancellationToken ct)
        => await scopes.GetAsync(actorUserId, ct) is { CityId: null };
}
