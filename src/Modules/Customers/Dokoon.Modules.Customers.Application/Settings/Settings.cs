// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Settings;

/// <summary>The contract's <c>Settings</c>.</summary>
public sealed record SettingsDto(bool NotifyOrders, bool NotifyPromos, bool NotifyNews);

public sealed record GetSettingsQuery(Guid UserId) : IQuery<Result<SettingsDto>>;

/// <summary>PUT replaces the whole object; a missing field is a 422, not "unchanged".</summary>
public sealed record UpdateSettingsCommand(Guid UserId, bool? NotifyOrders, bool? NotifyPromos, bool? NotifyNews) : ICommand<Result<SettingsDto>>;

public sealed class GetSettingsQueryHandler(ICustomerSettingsRepository settings) : IQueryHandler<GetSettingsQuery, Result<SettingsDto>>
{
    public ValueTask<Result<SettingsDto>> Handle(GetSettingsQuery query, CancellationToken cancellationToken) => throw new NotImplementedException();
}

public sealed class UpdateSettingsCommandHandler(ICustomerSettingsRepository settings) : ICommandHandler<UpdateSettingsCommand, Result<SettingsDto>>
{
    public ValueTask<Result<SettingsDto>> Handle(UpdateSettingsCommand command, CancellationToken cancellationToken) => throw new NotImplementedException();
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
