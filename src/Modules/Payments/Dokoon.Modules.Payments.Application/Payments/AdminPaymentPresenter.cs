using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;

namespace Dokoon.Modules.Payments.Application.Payments;

/// <summary>Builds the masked admin projection of a payment, including the actions the server allows on it.</summary>
public sealed class AdminPaymentPresenter(IAdminPaymentReads payments, IPaymentGatewayRegistry gateways)
{
    public const string InquiryAction = "INQUIRY";

    /// <summary>The order still waits for a payment; a verified one is about to be applied to it.</summary>
    public const string UnpaidOrder = "PENDING_PAYMENT";

    public bool CanRefundPartially(string kind)
        => gateways.Find(kind) is { SupportsRefund: true, SupportsPartialRefund: true };

    public async Task<AdminPaymentRow> DetailAsync(AdminPaymentCandidate found, OrderPaymentView? order, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(found);
        var row = Online(found, order);
        var trail = new List<AdminPaymentTrail> { new(found.Payment.CreatedAt, "Payment initiated.") };
        if (found.Payment.SettledAt is { } at && row.GatewayStatusText is { } outcome) trail.Add(new(at, outcome));
        var refunds = await payments.RefundsAsync(found.Payment.Id, ct);
        var payers = await payments.PayersAsync(found.Payment.Id, ct);
        return row with
        {
            Trail = trail,
            Refunds = refunds.Select(refund => new AdminPaymentRefund(refund.Id, refund.AmountToman,
                refund.Status == RefundStatus.Succeeded ? "DONE" : "PENDING", refund.CreatedAt,
                payers.GetValueOrDefault(refund.Id))).ToArray(),
        };
    }

    public static AdminPaymentRow Cash(CashPaymentOrder order)
        => new(order.Id, order.Id, order.Number, "CASH", null, null, null, order.Total, 0, 0, null, null,
            order.PaymentStatus == "cash_collected" ? "Cash collected." : "Cash payment.", order.PlacedAt, [], false);

    public AdminPaymentRow Online(AdminPaymentCandidate candidate, OrderPaymentView? order)
    {
        var payment = candidate.Payment;
        var verified = payment.Status == PaymentStatus.Succeeded;
        var debited = payment.FailureReason == "amount_mismatch";
        var mismatchType = payment.Purpose == "restaurant_debt" ? null : verified ? order switch
        {
            null => "CHARGED_WITHOUT_ORDER",
            { AppliedPaymentId: null } => "VERIFIED_WITHOUT_SETTLEMENT",
            { AppliedPaymentId: var applied } when applied != payment.Id => "DUPLICATE",
            _ => null,
        } : debited && order is null ? "CHARGED_WITHOUT_ORDER" : null;
        var refundStatus = candidate.Refunded >= payment.AmountToman ? "RESOLVED" : candidate.Pending > 0 ? "CHASING" : "OPEN";
        var mismatch = mismatchType is null ? null : new AdminPaymentMismatch(mismatchType, refundStatus);
        var state = payment.Status switch
        {
            PaymentStatus.Succeeded when candidate.Refunded >= payment.AmountToman => "REFUNDED",
            PaymentStatus.Succeeded when candidate.Pending > 0 => "REFUND_PENDING",
            PaymentStatus.Succeeded => "SUCCESS",
            PaymentStatus.Initiated => "PENDING",
            _ when debited => "CHARGED_UNVERIFIED",
            _ => "FAILED",
        };
        var status = payment.Status switch
        {
            PaymentStatus.Succeeded => "Gateway verified the payment.",
            PaymentStatus.Initiated => "Waiting for the gateway result.",
            PaymentStatus.Expired => "Payment attempt expired.",
            _ when debited => "Gateway reported a different paid amount.",
            _ => "Gateway did not verify the payment.",
        };
        var reference = DisplayReference(payment.RefNumber) ?? DisplayReference(payment.ProviderRef);
        var refundable = verified && payment.OrderId is not null ? Math.Max(0, payment.AmountToman - candidate.Refunded - candidate.Pending) : 0;
        var actions = new List<string>(2);
        if (payment.ProviderRef is not null && (state is "PENDING" or "CHARGED_UNVERIFIED" || mismatch is { Status: not "RESOLVED" }))
        {
            actions.Add(InquiryAction);
        }

        // Duplicate attempts are refundable by their own payment id, never by order id.
        // A mismatched amount is not refundable until its actual received amount is stored.
        if (refundable > 0 && order?.Status != UnpaidOrder)
        {
            actions.Add("REFUND");
        }

        return new(payment.Id, order?.OrderId, order?.Number, state, mismatch, null, DisplayCard(payment.CardMask),
            payment.AmountToman, candidate.Refunded, refundable, payment.Kind, reference, status, payment.CreatedAt, actions,
            payment.OrderId is not null && CanRefundPartially(payment.Kind),
            verified ? payment.SettledAt : null, Purpose: payment.Purpose, RestaurantId: payment.RestaurantId);
    }

    private static string? DisplayCard(string? card)
        => card is { Length: >= 8 and <= 32 } && card[^4..].All(char.IsAsciiDigit) &&
            card.All(character => char.IsAsciiDigit(character) || character is '*' or ' ' or '\u2022' or '-')
            ? $"******{card[^4..]}" : null;

    private static string? DisplayReference(string? value)
        => value is { Length: > 0 and <= 80 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? value : null;
}
