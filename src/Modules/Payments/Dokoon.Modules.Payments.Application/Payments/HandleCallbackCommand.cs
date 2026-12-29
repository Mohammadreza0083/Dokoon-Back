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
    ISettlePayment settle,
    IPaymentSettings settings) : ICommandHandler<HandleCallbackCommand, Result<Uri>>
{
    public async ValueTask<Result<Uri>> Handle(HandleCallbackCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var returnUrl = settings.ReturnUrl;

        var gateway = gateways.Find(request.Provider);
        if (gateway is null)
        {
            return returnUrl is { Length: > 0 } ? Redirect(returnUrl, null, "fail") : PaymentErrors.PaymentUnavailable;
        }

        var callback = gateway.ParseCallback(request.Query);
        if (callback is null)
        {
            return returnUrl is { Length: > 0 } ? Redirect(returnUrl, null, "fail") : PaymentErrors.PaymentUnavailable;
        }

        var payment = await store.FindAsync(gateway.Kind, callback.ProviderRef, cancellationToken);
        if (payment is null)
        {
            return returnUrl is { Length: > 0 } ? Redirect(returnUrl, null, "fail") : PaymentErrors.PaymentUnavailable;
        }

        if (callback.ReportedSuccess)
        {
            await settle.SettleAsync(payment.Id, cancellationToken);
        }
        else
        {
            await settle.SettleAfterUnsuccessfulCallbackAsync(payment.Id, cancellationToken);
        }

        var status = await store.StatusAsync(payment.Id, cancellationToken);
        if (payment.ReturnApp is { } returnApp && payment.Purpose == "restaurant_debt")
        {
            if (settings.DebtReturnUrl(returnApp) is not { } debtUrl) return PaymentErrors.PaymentUnavailable;
            var outcome = status == PaymentStatus.Succeeded ? "ok"
                : await store.FailureReasonAsync(payment.Id, cancellationToken) == "canceled_by_user" ? "cancel" : "fail";
            return AppendQuery(debtUrl, $"debtPay={outcome}");
        }

        return returnUrl is { Length: > 0 }
            ? Redirect(returnUrl, payment.OrderId, status == PaymentStatus.Succeeded ? "ok" : "fail")
            : PaymentErrors.PaymentUnavailable;
    }

    private static Uri Redirect(string returnUrl, Guid? orderId, string result)
    {
        var query = orderId is { } id ? $"orderId={id}&result={result}" : $"result={result}";
        return AppendQuery(returnUrl, query);
    }

    private static Uri AppendQuery(string returnUrl, string query)
    {
        var uri = new UriBuilder(returnUrl);
        uri.Query = uri.Query.Length > 1 ? $"{uri.Query[1..]}&{query}" : query;
        // UriBuilder normalizes authority-only custom schemes to a slash. Android deep links
        // register reports as the authority and the configured URL has no path.
        if (uri.Scheme == "ir.loghmechiapp.restaurant" && returnUrl.EndsWith("://reports", StringComparison.Ordinal))
        {
            return new Uri($"{returnUrl}{uri.Query}", UriKind.Absolute);
        }

        return uri.Uri;
    }
}
