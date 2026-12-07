using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;
using Riok.Mapperly.Abstractions;

namespace Dokoon.Modules.Customers.Application.Settings;

/// <summary>The contract's <c>Settings</c>.</summary>
public sealed record SettingsDto(bool NotifyOrders, bool NotifyPromos, bool NotifyNews);

public sealed record GetSettingsQuery(Guid UserId) : IQuery<Result<SettingsDto>>;

/// <summary>PUT replaces the whole object; a missing field is a 422, not "unchanged".</summary>
public sealed record UpdateSettingsCommand(Guid UserId, bool? NotifyOrders, bool? NotifyPromos, bool? NotifyNews) : ICommand<Result<SettingsDto>>;

public sealed class GetSettingsQueryHandler(ICustomerSettingsRepository settings) : IQueryHandler<GetSettingsQuery, Result<SettingsDto>>
{
    public async ValueTask<Result<SettingsDto>> Handle(GetSettingsQuery query, CancellationToken cancellationToken)
        => SettingsMapping.ToDto(await settings.GetOrCreateAsync(query.UserId, cancellationToken));
}

public sealed class UpdateSettingsCommandHandler(ICustomerSettingsRepository settings) : ICommandHandler<UpdateSettingsCommand, Result<SettingsDto>>
{
    public async ValueTask<Result<SettingsDto>> Handle(UpdateSettingsCommand command, CancellationToken cancellationToken)
    {
        if (command.NotifyOrders is not { } orders || command.NotifyPromos is not { } promos || command.NotifyNews is not { } news)
        {
            return CommonErrors.BadRequest;
        }

        var current = await settings.GetOrCreateAsync(command.UserId, cancellationToken);
        current.Replace(orders, promos, news);
        return SettingsMapping.ToDto(current);
    }
}

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class SettingsMapping
{
    public static partial SettingsDto ToDto(CustomerSettings value);
}

public sealed class GetSettingsQueryValidator : AbstractValidator<GetSettingsQuery>
{
    public GetSettingsQueryValidator() => RuleFor(x => x.UserId).NotEmpty();
}

public sealed class UpdateSettingsCommandValidator : AbstractValidator<UpdateSettingsCommand>
{
    public UpdateSettingsCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.NotifyOrders).NotNull();
        RuleFor(x => x.NotifyPromos).NotNull();
        RuleFor(x => x.NotifyNews).NotNull();
    }
}
