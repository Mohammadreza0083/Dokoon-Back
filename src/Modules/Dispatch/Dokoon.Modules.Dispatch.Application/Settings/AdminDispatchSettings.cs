using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Settings;

public static class DispatchSettingsPermissions
{
    public const string Read = "orders.view";
    public const string Write = "orders.manage";
}

public sealed record DispatchWaveRuleDto(double? RadiusKm, int Seconds);

public sealed record DispatchSettingsDto(int LeadMinutes, IReadOnlyList<DispatchWaveRuleDto> Waves, int RepeatSeconds)
{
    internal static DispatchSettingsDto From(DispatchWavePolicy policy)
        => new(policy.LeadMinutes, policy.Waves.Select(wave => new DispatchWaveRuleDto(wave.RadiusKm, wave.Seconds)).ToArray(),
            policy.RepeatSeconds);
}

public sealed record DispatchSettingsInput(int? LeadMinutes, IReadOnlyList<DispatchWaveRuleDto>? Waves, int? RepeatSeconds,
    string? Reason, string? Password)
{
    public override string ToString() => nameof(DispatchSettingsInput);
}

public sealed record GetDispatchSettings(Guid ActorUserId) : IQuery<Result<DispatchSettingsDto>>, IAdminRequest
{
    public string Permission => DispatchSettingsPermissions.Read;
}

public sealed record SaveDispatchSettings(Guid ActorUserId, DispatchSettingsInput Input)
    : ICommand<Result<DispatchSettingsDto>>, IAdminRequest
{
    public string Permission => DispatchSettingsPermissions.Write;
}

public sealed class GetDispatchSettingsValidator : AbstractValidator<GetDispatchSettings>
{
    public GetDispatchSettingsValidator() => RuleFor(request => request.ActorUserId).NotEmpty();
}

public sealed class SaveDispatchSettingsValidator : AbstractValidator<SaveDispatchSettings>
{
    public SaveDispatchSettingsValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Input.LeadMinutes).NotNull().InclusiveBetween(0, 30);
        RuleFor(request => request.Input.RepeatSeconds).NotNull().InclusiveBetween(15, 600);
        RuleFor(request => request.Input.Waves).Must(waves => waves is { Count: >= 1 and <= 5 });
        RuleForEach(request => request.Input.Waves).NotNull().ChildRules(wave =>
        {
            wave.RuleFor(rule => rule.RadiusKm).Must(radius => radius is null or >= 1 and <= 100);
            wave.RuleFor(rule => rule.Seconds).InclusiveBetween(15, 600);
        });
        RuleFor(request => (request.Input.Reason ?? string.Empty).Trim()).NotEmpty().Length(10, 500);
        RuleFor(request => request.Input.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class AdminDispatchSettings(IAdminCityScope scopes, IAdminRiskConfirmation confirmation,
    IDispatchWavePolicyStore policies, IAdminAuditLog audit, TimeProvider clock)
    : IQueryHandler<GetDispatchSettings, Result<DispatchSettingsDto>>, ICommandHandler<SaveDispatchSettings, Result<DispatchSettingsDto>>
{
    public async ValueTask<Result<DispatchSettingsDto>> Handle(GetDispatchSettings request, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(request.ActorUserId, cancellationToken) is not { CityId: null })
        {
            return CommonErrors.Forbidden;
        }

        return DispatchSettingsDto.From(await policies.ReadAsync(cancellationToken));
    }

    public async ValueTask<Result<DispatchSettingsDto>> Handle(SaveDispatchSettings request, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(request.ActorUserId, cancellationToken) is not { CityId: null })
        {
            return CommonErrors.Forbidden;
        }

        var verified = await confirmation.VerifyAsync(request.ActorUserId, request.Input.Password!, cancellationToken);
        if (verified.IsFailure)
        {
            return verified.Error;
        }

        var policy = new DispatchWavePolicy(request.Input.LeadMinutes!.Value, request.Input.Waves!.Select(wave => new DispatchWaveRule(wave.RadiusKm, wave.Seconds)).ToArray(),
            request.Input.RepeatSeconds!.Value);
        await policies.WriteAsync(policy, request.ActorUserId, clock.GetUtcNow(), request.Input.Reason!.Trim(), cancellationToken);
        await audit.WriteAsync(request.ActorUserId, "dispatch.settings.updated", "dispatch", cancellationToken);
        return DispatchSettingsDto.From(policy);
    }
}
