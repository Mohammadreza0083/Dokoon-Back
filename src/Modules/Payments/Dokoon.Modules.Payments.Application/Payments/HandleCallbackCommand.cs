using Dokoon.BuildingBlocks.Application;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Payments.Application.Payments;

/// <summary>
/// The browser return from a gateway. It always redirects to the app: the query string is never
/// trusted, only a server-side verify (under a row lock) can succeed the payment.
/// </summary>
public sealed record HandleCallbackCommand(string Provider, IReadOnlyDictionary<string, string> Query)
    : ICommand<Result<Uri>>, INonTransactionalCommand;

public sealed class HandleCallbackCommandValidator : AbstractValidator<HandleCallbackCommand>
{
    public HandleCallbackCommandValidator()
    {
        RuleFor(command => command.Provider).NotEmpty().MaximumLength(32);
        RuleFor(command => command.Query).NotNull();
    }
}

public sealed class HandleCallbackCommandHandler(
    IPaymentGatewayRegistry gateways,
    IPaymentStore store,
    IPaymentSettlementStore settlement,
    ISettlePayment settle,
    IPaymentSettings settings,
    TimeProvider clock) : ICommandHandler<HandleCallbackCommand, Result<Uri>>
{
    public async ValueTask<Result<Uri>> Handle(HandleCallbackCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (settings.ReturnUrl is not { Length: > 0 } returnUrl)
        {
            return PaymentErrors.PaymentUnavailable;
        }

        var gateway = gateways.Find(request.Provider);
        if (gateway is null)
        {
            return Redirect(returnUrl, null, "fail");
        }

        var callback = gateway.ParseCallback(request.Query);
        if (callback is null)
        {
            return Redirect(returnUrl, null, "fail");
        }

        var payment = await store.FindAsync(gateway.Kind, callback.ProviderRef, cancellationToken);
        if (payment is null)
        {
            return Redirect(returnUrl, null, "fail");
        }

        if (callback.ReportedSuccess)
        {
            await settle.SettleAsync(payment.Id, cancellationToken);
        }
        else
        {
            await settlement.ExecuteLockedAsync(payment.Id, (locked, _) =>
            {
                locked?.Fail("canceled_by_user", clock.GetUtcNow());
                return Task.CompletedTask;
            }, cancellationToken);
        }

        var status = await store.StatusAsync(payment.Id, cancellationToken);
        return Redirect(returnUrl, payment.OrderId, status == PaymentStatus.Succeeded ? "ok" : "fail");
    }

    private static Uri Redirect(string returnUrl, Guid? orderId, string result)
    {
        var query = orderId is { } id ? $"orderId={id}&result={result}" : $"result={result}";
        var uri = new UriBuilder(returnUrl);
        uri.Query = uri.Query.Length > 1 ? $"{uri.Query[1..]}&{query}" : query;
        return uri.Uri;
    }
}
