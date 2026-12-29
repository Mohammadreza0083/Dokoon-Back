using Dokoon.BuildingBlocks.Application;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record DebtPaymentRequest(long Amount);
public sealed record DebtPaymentInit(string Provider, string RedirectUrl, DateTimeOffset ExpiresAt);

public sealed record StartRestaurantDebtPaymentCommand(Guid ManagerId, long Amount, bool IsCookieSession)
    : ICommand<Result<DebtPaymentInit>>, INonTransactionalCommand;

public sealed class StartRestaurantDebtPaymentValidator : AbstractValidator<StartRestaurantDebtPaymentCommand>
{
    public StartRestaurantDebtPaymentValidator()
    {
        RuleFor(command => command.ManagerId).NotEmpty();
        RuleFor(command => command.Amount).GreaterThan(0);
    }
}

public sealed class StartRestaurantDebtPaymentHandler(IRestaurantCatalog catalog, RestaurantDebtReader debts, IDebtPaymentInitiator payments)
    : ICommandHandler<StartRestaurantDebtPaymentCommand, Result<DebtPaymentInit>>
{
    public async ValueTask<Result<DebtPaymentInit>> Handle(StartRestaurantDebtPaymentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await catalog.RestaurantOfManagerAsync(command.ManagerId, cancellationToken) is not { } restaurantId)
        {
            return CommonErrors.Forbidden;
        }

        var outstanding = (await debts.ReadAsync(restaurantId, null, cancellationToken)).Sum(account => account.Outstanding);
        if (outstanding == 0)
        {
            return new Error("NO_DEBT", "The restaurant has no outstanding debt.", ErrorKind.Conflict);
        }

        if (command.Amount > outstanding)
        {
            return new Error("AMOUNT_INVALID", "The amount exceeds the restaurant's outstanding debt.", ErrorKind.Validation);
        }

        var started = await payments.StartAsync(new DebtPaymentStartRequest(restaurantId, command.ManagerId,
            command.Amount, command.IsCookieSession ? "restaurant-web" : "restaurant-android"), cancellationToken);
        return started.IsSuccess
            ? new DebtPaymentInit(started.Value.Provider, started.Value.RedirectUrl, started.Value.ExpiresAt)
            : started.Error;
    }
}
