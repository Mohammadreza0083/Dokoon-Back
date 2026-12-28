using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

/// <summary>DefaultPercent is the global commission rate, shown while the fee percent is null.</summary>
public sealed record FaultCostSettings(decimal? FaultCancelFeePercent, decimal DefaultPercent);

public sealed record FaultCostSettingsInput([property: JsonRequired] decimal? FaultCancelFeePercent, string? Reason, string? Password)
{
    public override string ToString() => nameof(FaultCostSettingsInput);
}

public sealed record GetAdminFaultCostSettings(Guid ActorUserId) : IQuery<Result<FaultCostSettings>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed record UpdateAdminFaultCostSettings(Guid ActorUserId, FaultCostSettingsInput Input, string? RemoteIpAddress)
    : ICommand<Result<FaultCostSettings>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
    public override string ToString() => nameof(UpdateAdminFaultCostSettings);
}

public sealed class GetAdminFaultCostSettingsValidator : AbstractValidator<GetAdminFaultCostSettings>
{
    public GetAdminFaultCostSettingsValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class UpdateAdminFaultCostSettingsValidator : AbstractValidator<UpdateAdminFaultCostSettings>
{
    public UpdateAdminFaultCostSettingsValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Input.FaultCancelFeePercent)
            .Must(percent => percent is null || percent is >= 0 and <= 100 && decimal.Round(percent.Value, 2) == percent)
            .WithMessage("The cancel fee must be between 0 and 100 percent, to two decimal places, or null.");
        RuleFor(command => command.Input.Reason).Must(reason => reason?.Trim().Length is >= 10 and <= 500);
        RuleFor(command => command.Input.Password).NotEmpty().MaximumLength(128);
        RuleFor(command => command.RemoteIpAddress).MaximumLength(64);
    }
}

public sealed class AdminFaultCostSettingsHandler(IAdminCityScope scopes, IAdminRiskConfirmation confirmation,
    IFaultCostPolicy faultCosts, IGlobalFinancePolicy finance, IFinanceSettingsStore store, IAdminAuditLog audit, TimeProvider clock)
    : IQueryHandler<GetAdminFaultCostSettings, Result<FaultCostSettings>>,
        ICommandHandler<UpdateAdminFaultCostSettings, Result<FaultCostSettings>>
{
    private static readonly Error ForbiddenRole = new("FORBIDDEN_ROLE",
        "Only a global administrator can manage fault costs.", ErrorKind.Forbidden);

    public async ValueTask<Result<FaultCostSettings>> Handle(GetAdminFaultCostSettings query, CancellationToken cancellationToken)
        => await scopes.GetAsync(query.ActorUserId, cancellationToken) is { CityId: null }
            ? await ToDtoAsync(await faultCosts.ReadAsync(cancellationToken), cancellationToken) : ForbiddenRole;

    public async ValueTask<Result<FaultCostSettings>> Handle(UpdateAdminFaultCostSettings command, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(command.ActorUserId, cancellationToken) is not { CityId: null })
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
        var before = await faultCosts.ReadAsync(cancellationToken);
        var after = new FaultCostPolicy(input.FaultCancelFeePercent);
        store.Append(before, after, new SettingsChange(command.ActorUserId, clock.GetUtcNow(), input.Reason!.Trim(),
            command.RemoteIpAddress));
        await audit.WriteAsync(command.ActorUserId, "finance.fault-costs.updated", "global", cancellationToken);
        return await ToDtoAsync(after, cancellationToken);
    }

    private async Task<FaultCostSettings> ToDtoAsync(FaultCostPolicy policy, CancellationToken ct)
        => new(policy.FaultCancelFeePercent, (await finance.ReadAsync(ct)).DefaultCommissionRate);
}
