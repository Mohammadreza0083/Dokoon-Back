using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Payments.Application.Gateways;

/// <summary>The gateway settings the admin manages; the implementation owns the Payments schema access.</summary>
public interface IGatewaySettingsStore
{
    Task<IReadOnlyList<PaymentGatewaySetting>> ListAsync(CancellationToken ct);

    Task<PaymentGatewaySetting?> FindAsync(Guid id, CancellationToken ct);

    Task<PaymentGatewaySetting?> FindArchivedAsync(string kind, CancellationToken ct);

    /// <summary>True for an archived gateway too: only the tested flow may bring it back.</summary>
    Task<bool> KindExistsAsync(string kind, CancellationToken ct);

    void Add(PaymentGatewaySetting setting);

    void Remove(PaymentGatewaySetting setting);
}

public sealed record ListGatewaysQuery(Guid AdminUserId) : IQuery<Result<IReadOnlyList<GatewayDto>>>;

public sealed class ListGatewaysQueryValidator : AbstractValidator<ListGatewaysQuery>
{
    public ListGatewaysQueryValidator() => RuleFor(query => query.AdminUserId).NotEmpty();
}

public sealed class ListGatewaysQueryHandler(IAdminCityScope scope, IGatewaySettingsStore settings, IPaymentGatewayRegistry gateways)
    : IQueryHandler<ListGatewaysQuery, Result<IReadOnlyList<GatewayDto>>>
{
    public async ValueTask<Result<IReadOnlyList<GatewayDto>>> Handle(ListGatewaysQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await scope.GetAsync(request.AdminUserId, cancellationToken) is not { CityId: null })
        {
            return CommonErrors.Forbidden;
        }

        var rows = await settings.ListAsync(cancellationToken);
        return Result<IReadOnlyList<GatewayDto>>.Success(
            rows.Select(row => GatewayMapping.ToDto(row, gateways)).ToArray());
    }
}

public sealed record AddGatewayCommand(Guid AdminUserId, string Kind, int Priority) : ICommand<Result<GatewayDto>>;

public sealed class AddGatewayCommandValidator : AbstractValidator<AddGatewayCommand>
{
    public AddGatewayCommandValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.Kind).NotEmpty();
        RuleFor(command => command.Priority)
            .InclusiveBetween(PaymentGatewaySetting.MinPriority, PaymentGatewaySetting.MaxPriority);
    }
}

public sealed class AddGatewayCommandHandler(IAdminCityScope scope, IGatewaySettingsStore settings, IPaymentGatewayRegistry gateways,
    IAdminAuditLog audit, TimeProvider clock) : ICommandHandler<AddGatewayCommand, Result<GatewayDto>>
{
    public async ValueTask<Result<GatewayDto>> Handle(AddGatewayCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await scope.GetAsync(request.AdminUserId, cancellationToken) is not { CityId: null })
        {
            return CommonErrors.Forbidden;
        }

        var added = PaymentGatewaySetting.Add(request.Kind, request.Priority, clock.GetUtcNow());
        if (added.IsFailure)
        {
            return added.Error;
        }

        if (await settings.KindExistsAsync(request.Kind, cancellationToken))
        {
            return PaymentErrors.GatewayExists;
        }

        settings.Add(added.Value);
        await audit.WriteAsync(request.AdminUserId, GatewayAdminPolicy.Added, added.Value.Id.ToString(), cancellationToken);
        return GatewayMapping.ToDto(added.Value, gateways);
    }
}

public sealed record UpdateGatewayCommand(Guid AdminUserId, Guid Id, bool? Enabled, int? Priority)
    : ICommand<Result<GatewayDto>>;

public sealed class UpdateGatewayCommandValidator : AbstractValidator<UpdateGatewayCommand>
{
    public UpdateGatewayCommandValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Priority)
            .InclusiveBetween(PaymentGatewaySetting.MinPriority, PaymentGatewaySetting.MaxPriority)
            .When(command => command.Priority is not null);
        RuleFor(command => command).Must(command => command.Enabled is not null || command.Priority is not null)
            .WithMessage("Nothing to update.");
    }
}

public sealed class UpdateGatewayCommandHandler(IAdminCityScope scope, IGatewaySettingsStore settings, IPaymentGatewayRegistry gateways,
    IBrowserGatewayStore browser, IAdminAuditLog audit, TimeProvider clock) : ICommandHandler<UpdateGatewayCommand, Result<GatewayDto>>
{
    public async ValueTask<Result<GatewayDto>> Handle(UpdateGatewayCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await scope.GetAsync(request.AdminUserId, cancellationToken) is not { CityId: null })
        {
            return CommonErrors.Forbidden;
        }

        await browser.LockAsync(cancellationToken);
        var setting = await settings.FindAsync(request.Id, cancellationToken);
        if (setting is null)
        {
            return CommonErrors.NotFound;
        }

        var now = clock.GetUtcNow();
        if (request.Enabled is { } enabled)
        {
            if (enabled)
            {
                var gateway = gateways.Find(setting.Kind);
                var enabledResult = setting.Enable(gateway?.IsConfigured == true, now, gateway?.CredentialFingerprint);
                if (enabledResult.IsFailure)
                {
                    return enabledResult.Error;
                }
            }
            else
            {
                var managed = setting.IsDefault || setting.RequiresConnectionTest;
                if (managed && GatewayDirectory.IsProtected(setting, await settings.ListAsync(cancellationToken), gateways))
                {
                    return PaymentGatewaySetting.LastDefault;
                }

                setting.Disable(now);
            }
        }

        if (request.Priority is { } priority)
        {
            var priorityResult = setting.SetPriority(priority);
            if (priorityResult.IsFailure)
            {
                return priorityResult.Error;
            }
        }

        await audit.WriteAsync(request.AdminUserId, GatewayAdminPolicy.Updated, setting.Id.ToString(), cancellationToken);
        return GatewayMapping.ToDto(setting, gateways);
    }
}

public sealed record DeleteGatewayCommand(Guid AdminUserId, Guid Id) : ICommand<Result<Unit>>;

public sealed class DeleteGatewayCommandValidator : AbstractValidator<DeleteGatewayCommand>
{
    public DeleteGatewayCommandValidator()
    {
        RuleFor(command => command.AdminUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeleteGatewayCommandHandler(IAdminCityScope scope, IGatewaySettingsStore settings, IBrowserGatewayStore browser, IAdminAuditLog audit)
    : ICommandHandler<DeleteGatewayCommand, Result<Unit>>
{
    public async ValueTask<Result<Unit>> Handle(DeleteGatewayCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await scope.GetAsync(request.AdminUserId, cancellationToken) is not { CityId: null })
        {
            return CommonErrors.Forbidden;
        }

        await browser.LockAsync(cancellationToken);
        var setting = await settings.FindAsync(request.Id, cancellationToken);
        if (setting is null)
        {
            return CommonErrors.NotFound;
        }

        if (setting.Enabled)
        {
            return PaymentErrors.GatewayEnabled;
        }

        if (setting.RequiresConnectionTest)
        {
            return PaymentGatewaySetting.ArchiveRequired;
        }

        settings.Remove(setting);
        await audit.WriteAsync(request.AdminUserId, GatewayAdminPolicy.Deleted, setting.Id.ToString(), cancellationToken);
        return Result<Unit>.Success(Unit.Value);
    }
}

public static class GatewayMapping
{
    public static GatewayDto ToDto(PaymentGatewaySetting setting, IPaymentGatewayRegistry gateways)
    {
        ArgumentNullException.ThrowIfNull(setting);
        ArgumentNullException.ThrowIfNull(gateways);
        var gateway = gateways.Find(setting.Kind);
        return new GatewayDto(setting.Id, setting.Kind, setting.Enabled, setting.Priority,
            gateway?.IsConfigured ?? false, gateway?.SupportsRefund ?? false);
    }
}
