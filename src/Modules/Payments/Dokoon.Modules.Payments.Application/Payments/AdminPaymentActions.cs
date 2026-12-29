using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Payments.Application.Payments;

public sealed record AdminRefundForm(long? Amount, string? Payer, string? ReasonCode, string? TicketId, string? Reason, string? Password)
{
    public override string ToString() => nameof(AdminRefundForm);
}

public sealed record InquireAdminPayment(Guid ActorUserId, Guid Id, Guid RequestKey, string? IpAddress)
    : ICommand<Result<AdminInquiryResult>>, IAdminRequest
{
    public string Permission => GatewayAdminPolicy.Manage;
}

/// <summary>Refunds by payment id (a payment no order uses) or by order id (the payment that order uses).</summary>
public sealed record RequestAdminRefund(Guid ActorUserId, Guid TargetId, bool ByOrder, Guid RequestKey, AdminRefundForm Input,
    string? IpAddress) : ICommand<Result<AdminRefundResult>>, IAdminRequest
{
    public string Permission => GatewayAdminPolicy.Manage;
}

public sealed record AdminInquiryResult(bool Answered, string Message, AdminPaymentRow Payment);
public sealed record PersonalRefundCode(string Code, long Amount, DateTimeOffset ExpiresAt);
public sealed record AdminRefundResult(string Method, long Amount, string Payer, PersonalRefundCode? PersonalCode = null,
    long? NewCommission = null);

public sealed class InquireAdminPaymentValidator : AbstractValidator<InquireAdminPayment>
{
    public InquireAdminPaymentValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Id).NotEmpty();
        RuleFor(request => request.RequestKey).NotEmpty();
        RuleFor(request => request.IpAddress).MaximumLength(64);
    }
}

public sealed class RequestAdminRefundValidator : AbstractValidator<RequestAdminRefund>
{
    public RequestAdminRefundValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.TargetId).NotEmpty();
        RuleFor(request => request.RequestKey).NotEmpty();
        RuleFor(request => request.IpAddress).MaximumLength(64);
        RuleFor(request => request.Input.Amount).NotNull().GreaterThanOrEqualTo(1);
        RuleFor(request => request.Input.Payer).Must(payer => payer is "RESTAURANT" or "LOGHMECHI");
        RuleFor(request => request.Input.Payer).Equal("LOGHMECHI").When(request => !request.ByOrder)
            .WithMessage("Loghme Chi pays for a refund without an order.");
        RuleFor(request => request.Input.ReasonCode)
            .Must(code => code is "missing_or_wrong" or "quality" or "late" or "courier_issue" or "other");
        RuleFor(request => request.Input.TicketId).MaximumLength(64);
        RuleFor(request => (request.Input.Reason ?? string.Empty).Trim()).Length(10, 500);
        RuleFor(request => request.Input.Password).NotEmpty().MaximumLength(128);
    }
}

/// <summary>Writes run in the command's transaction; every lock is held until it ends.</summary>
public interface IAdminPaymentActionStore
{
    /// <summary>Serializes requests that share an idempotency key.</summary>
    Task LockRequestAsync(Guid actorUserId, Guid requestKey, CancellationToken ct);
    Task<AdminPaymentAction?> FindAsync(Guid actorUserId, Guid requestKey, CancellationToken ct);
    Task<IReadOnlyList<Guid>> SucceededPaymentsAsync(Guid orderId, CancellationToken ct);

    /// <summary>Locks the payment row, the same lock the automatic refunds take, and reads it fresh.</summary>
    Task<Payment?> LockPaymentAsync(Guid paymentId, CancellationToken ct);

    /// <summary>Totals of every refund that is not failed; the second one leaves out the pickup delivery fee.</summary>
    Task<(long Reserved, long WithoutPickupFee)> ReservedAsync(Guid paymentId, CancellationToken ct);
    void Add(Refund refund);
    void Add(AdminPaymentAction action);
    Task FlushAsync(CancellationToken ct);
}

public sealed record CashRefundRequest(Guid ActorUserId, Guid OrderId, Guid RequestKey, long Amount, string Payer,
    string ReasonCode, string? TicketId, string Reason, string? IpAddress);

/// <summary>
/// Refunds a cash order with a single-use personal discount code (D-218). The implementation owns the cap,
/// the replay and the audit of the code it issues. Promotions has no contract for personal codes yet.
/// </summary>
public interface ICashRefunds
{
    Task<Result<AdminRefundResult>> RefundAsync(CashRefundRequest request, CancellationToken ct);
}

public sealed class AdminPaymentInquiryHandler(IAdminCityScope scopes, IAdminPaymentReads payments, IOrderPaymentView orders,
    IAdminCashPayments cash, IAdminPaymentActionStore store, ISettlePayment settle, IPaymentGatewayRegistry gateways,
    AdminPaymentPresenter presenter, IPaymentAlerts alerts, TimeProvider clock)
    : ICommandHandler<InquireAdminPayment, Result<AdminInquiryResult>>
{
    private const string Unanswered = "The gateway has not answered yet. Try again shortly.";

    public async ValueTask<Result<AdminInquiryResult>> Handle(InquireAdminPayment request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await scopes.GetAsync(request.ActorUserId, cancellationToken) is not { } scope) return CommonErrors.Forbidden;

        if (await payments.FindAsync(request.Id, cancellationToken) is not { } found)
        {
            return await CashErrorAsync(request.Id, scope, cancellationToken);
        }

        var order = await OrderAsync(found.Payment.OrderId, cancellationToken);
        if (!scope.Allows(order?.CityId)) return PaymentActionErrors.ForbiddenCity;

        var command = new AdminPaymentCommand(AdminPaymentAction.Inquiry, request.Id);
        await store.LockRequestAsync(request.ActorUserId, request.RequestKey, cancellationToken);
        if (await store.FindAsync(request.ActorUserId, request.RequestKey, cancellationToken) is { } previous)
        {
            return AdminPaymentReceipt.Replay<AdminInquiryResult>(previous, command);
        }

        if (!presenter.Online(found, order).Actions.Contains(AdminPaymentPresenter.InquiryAction))
        {
            return PaymentActionErrors.NotInquirable;
        }

        var (answered, message) = found.Payment.Status == PaymentStatus.Initiated
            ? await SettleAsync(request.Id, cancellationToken)
            : await AskAsync(found.Payment, cancellationToken);

        found = await payments.FindAsync(request.Id, cancellationToken)
            ?? throw new InvalidOperationException("The inquired payment disappeared.");
        var row = await presenter.DetailAsync(found, order, cancellationToken);
        var result = new AdminInquiryResult(answered, message ?? row.GatewayStatusText!, row);
        store.Add(AdminPaymentAction.Record(request.ActorUserId, request.RequestKey, command, request.Id, null, null,
            request.IpAddress, AdminPaymentReceipt.Write(result), clock.GetUtcNow()));
        return result;
    }

    /// <summary>The shared settlement locks the attempt and ignores one that is already final.</summary>
    private async Task<(bool Answered, string? Message)> SettleAsync(Guid paymentId, CancellationToken ct)
    {
        await settle.SettleAfterUnsuccessfulCallbackAsync(paymentId, ct);
        await store.FlushAsync(ct);
        var settled = await payments.FindAsync(paymentId, ct);
        return settled is { Payment.Status: not PaymentStatus.Initiated } ? (true, null) : (false, Unanswered);
    }

    /// <summary>A final attempt never changes here; the answer only tells the admin what the gateway holds.</summary>
    private async Task<(bool Answered, string? Message)> AskAsync(Payment payment, CancellationToken ct)
    {
        if (gateways.Find(payment.Kind) is not { } gateway) return (false, Unanswered);

        var inquiry = await gateway.InquireAsync(payment.ProviderRef!, payment.AmountToman * 10, ct);
        switch (inquiry.IsSuccess ? inquiry.Value.State : GatewayPaymentState.Unknown)
        {
            case GatewayPaymentState.Verified:
            case GatewayPaymentState.PaidUnverified:
                return (true, "The gateway holds the payment as paid.");
            case GatewayPaymentState.Failed:
            case GatewayPaymentState.Reversed:
                if (payment.Status == PaymentStatus.Succeeded) alerts.Raise("gateway_mismatch", payment.Id);
                return (true, "The gateway reports the payment as failed or reversed.");
            default:
                return (false, Unanswered);
        }
    }

    private async Task<OrderPaymentView?> OrderAsync(Guid? orderId, CancellationToken ct)
        => orderId is { } id ? (await orders.GetAsync([id], ct)).SingleOrDefault() : null;

    /// <summary>The panel lists a cash order as a payment row, but there is no gateway to ask.</summary>
    private async Task<Error> CashErrorAsync(Guid orderId, AdminCityScope scope, CancellationToken ct)
    {
        if (await cash.FindAsync(orderId, null, ct) is null) return CommonErrors.NotFound;
        var order = await OrderAsync(orderId, ct);
        return scope.Allows(order?.CityId) ? PaymentActionErrors.NotInquirable : PaymentActionErrors.ForbiddenCity;
    }
}

public sealed class AdminRefundRequestHandler(IAdminCityScope scopes, IAdminRiskConfirmation confirmation,
    IAdminPaymentReads payments, IOrderPaymentView orders, IAdminCashPayments cash, IAdminPaymentActionStore store,
    ICashRefunds cashRefunds, AdminPaymentPresenter presenter, TimeProvider clock)
    : ICommandHandler<RequestAdminRefund, Result<AdminRefundResult>>
{
    public async ValueTask<Result<AdminRefundResult>> Handle(RequestAdminRefund request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await scopes.GetAsync(request.ActorUserId, cancellationToken) is not { } scope) return CommonErrors.Forbidden;

        var orderId = request.TargetId;
        if (!request.ByOrder)
        {
            if (await payments.FindAsync(request.TargetId, cancellationToken) is not { } found) return CommonErrors.NotFound;
            if (found.Payment.OrderId is not { } linkedOrder)
                return scope.CityId is null ? PaymentActionErrors.NotRefundable : PaymentActionErrors.ForbiddenCity;
            orderId = linkedOrder;
        }

        var order = (await orders.GetAsync([orderId], cancellationToken)).SingleOrDefault();
        if (request.ByOrder && order is null) return CommonErrors.NotFound;
        if (!scope.Allows(order?.CityId)) return PaymentActionErrors.ForbiddenCity;

        var input = request.Input;
        var confirmed = await confirmation.VerifyAsync(request.ActorUserId, input.Password!, cancellationToken);
        if (confirmed.IsFailure) return confirmed.Error;

        var command = new AdminPaymentCommand(
            request.ByOrder ? AdminPaymentAction.OrderRefund : AdminPaymentAction.PaymentRefund, request.TargetId,
            input.Amount!.Value, input.Payer, input.ReasonCode, input.TicketId, input.Reason!.Trim());
        if (request.ByOrder && await cash.FindAsync(orderId, null, cancellationToken) is { } cashOrder)
        {
            if (input.Amount == cashOrder.Total && !IsTerminal(order!))
            {
                return PaymentActionErrors.OrderNotCanceled;
            }

            return await cashRefunds.RefundAsync(new CashRefundRequest(request.ActorUserId, orderId, request.RequestKey,
                input.Amount.Value, input.Payer!, input.ReasonCode!, input.TicketId, command.Reason!, request.IpAddress),
                cancellationToken);
        }

        await store.LockRequestAsync(request.ActorUserId, request.RequestKey, cancellationToken);
        if (await store.FindAsync(request.ActorUserId, request.RequestKey, cancellationToken) is { } previous)
        {
            return AdminPaymentReceipt.Replay<AdminRefundResult>(previous, command);
        }

        return await TargetPaymentAsync(request, order, cancellationToken) is { } paymentId
            ? await RefundAsync(request, command, paymentId, order, cancellationToken)
            : PaymentActionErrors.NotRefundable;
    }

    private static bool IsTerminal(OrderPaymentView order)
        => order.Status is "DELIVERED" or "CANCELED_BY_CUSTOMER" or "REJECTED" or "EXPIRED" or "PAYMENT_FAILED";

    /// <summary>Null when the payment cannot be refunded through this route.</summary>
    private async Task<Guid?> TargetPaymentAsync(RequestAdminRefund request, OrderPaymentView? order, CancellationToken ct)
    {
        // Until the order applies the verified payment, a refund would race its release to the restaurant.
        if (order?.Status == AdminPaymentPresenter.UnpaidOrder) return null;
        if (!request.ByOrder)
        {
            // A paid legacy order without an applied id cannot prove that this attempt is independent.
            if (order?.AppliedPaymentId == request.TargetId ||
                order is { AppliedPaymentId: null, PaymentStatus: "paid" or "refunded" })
            {
                return null;
            }

            return request.TargetId;
        }

        if (order!.AppliedPaymentId is { } applied) return applied;

        var succeeded = await store.SucceededPaymentsAsync(order.OrderId, ct);
        return succeeded.Count == 1 ? succeeded[0] : null;
    }

    private async Task<Result<AdminRefundResult>> RefundAsync(RequestAdminRefund request, AdminPaymentCommand command,
        Guid paymentId, OrderPaymentView? order, CancellationToken ct)
    {
        if (await store.LockPaymentAsync(paymentId, ct) is not { } payment) return CommonErrors.NotFound;

        var now = clock.GetUtcNow();
        var amount = command.Amount!.Value;
        var (reserved, withoutPickupFee) = await store.ReservedAsync(paymentId, ct);
        var requested = Refund.RequestByAdmin(payment, reserved, amount, presenter.CanRefundPartially(payment.Kind), now);
        if (requested.IsFailure) return requested.Error;
        if (request.ByOrder && amount == payment.AmountToman - reserved && !IsTerminal(order!))
        {
            return PaymentActionErrors.OrderNotCanceled;
        }

        // A duplicate attempt is independent of the order's applied payment and is refunded manually.
        if (!request.ByOrder && order?.AppliedPaymentId is { } applied && applied != paymentId)
        {
            requested.Value.RequireManual(now);
        }

        // Switching to pickup already took the delivery fee out of the order's gross total.
        long? commission = request.ByOrder
            ? Refund.CommissionAfter(order!.CommissionBase ?? order.GrossTotal, withoutPickupFee + amount, order.CommissionPercent)
            : null;
        var result = new AdminRefundResult("CARD", amount, command.Payer!, null, commission);
        store.Add(requested.Value);
        store.Add(AdminPaymentAction.Record(request.ActorUserId, request.RequestKey, command, paymentId, requested.Value.Id,
            payment.AmountToman - reserved, request.IpAddress, AdminPaymentReceipt.Write(result), now));
        return result;
    }
}

/// <summary>Stores the first answer of a key and returns it only for the same command.</summary>
internal static class AdminPaymentReceipt
{
    public static string Write<T>(T response) => JsonSerializer.Serialize(response, JsonSerializerOptions.Web);

    public static Result<T> Replay<T>(AdminPaymentAction action, AdminPaymentCommand command)
        => action.Matches(command)
            ? JsonSerializer.Deserialize<T>(action.ResponseJson, JsonSerializerOptions.Web)
                ?? throw new InvalidOperationException("The stored payment action has no response.")
            : PaymentActionErrors.KeyReused;
}
