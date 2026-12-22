using System.Globalization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record SettlementCopyDto(string Value);

public sealed record CopySettlementFieldCommand(Guid ActorUserId, Guid Id, string? Field)
    : ICommand<Result<SettlementCopyDto>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed class CopySettlementFieldValidator : AbstractValidator<CopySettlementFieldCommand>
{
    public CopySettlementFieldValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Field).Must(field => field is "AMOUNT" or "SHEBA" or "HOLDER");
    }
}

public sealed class CopySettlementFieldHandler(IAdminCityScope scopes, IFrozenStatementStore store, IAdminAuditLog audit)
    : ICommandHandler<CopySettlementFieldCommand, Result<SettlementCopyDto>>
{
    public async ValueTask<Result<SettlementCopyDto>> Handle(CopySettlementFieldCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = await scopes.GetAsync(command.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var statement = await store.FindAsync(command.Id, scope.CityId, cancellationToken);
        if (statement is null)
        {
            return CommonErrors.NotFound;
        }

        if (command.Field != "AMOUNT")
        {
            return new Error("PAYOUT_ACCOUNT_UNAVAILABLE", "The statement has no verified bank details.", ErrorKind.Conflict);
        }

        if (statement.Net <= 0)
        {
            return new Error("NOT_PAYABLE", "The frozen statement has no payable amount.", ErrorKind.Conflict);
        }

        await audit.WriteAsync(command.ActorUserId, "restaurant.settlement.amount.copied", statement.Id.ToString(), cancellationToken);
        return new SettlementCopyDto(statement.Net.ToString(CultureInfo.InvariantCulture));
    }
}
