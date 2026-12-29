using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Application.Payments;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Dokoon.Modules.Payments.Tests;

public sealed class AdminRefundRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 8, 0, 0, TimeSpan.Zero);
    private readonly IAdminPaymentActionStore _store = Substitute.For<IAdminPaymentActionStore>();
    private readonly ICashRefunds _cashRefunds = Substitute.For<ICashRefunds>();
    private readonly IAdminPaymentReads _payments = Substitute.For<IAdminPaymentReads>();
    private readonly IOrderPaymentView _orders = Substitute.For<IOrderPaymentView>();
    private readonly IAdminCashPayments _cash = Substitute.For<IAdminCashPayments>();
    private readonly IPaymentGatewayRegistry _gateways = Substitute.For<IPaymentGatewayRegistry>();

    [Theory]
    [InlineData("PLACED", 0)]
    [InlineData("ACCEPTED", 25)]
    [InlineData("PREPARING", 0)]
    [InlineData("READY", 0)]
    [InlineData("ON_THE_WAY", 0)]
    public async Task Entire_remaining_order_payment_requires_a_terminal_order(string status, long reserved)
    {
        var payment = Paid();
        var order = Order(payment, status);
        var handler = Handler(payment, order);
        _store.ReservedAsync(payment.Id, Arg.Any<CancellationToken>()).Returns((reserved, reserved));

        var result = await handler.Handle(Request(order.OrderId, true, 100 - reserved), CancellationToken.None);

        result.Error.Code.ShouldBe("ORDER_NOT_CANCELED");
        _store.DidNotReceive().Add(Arg.Any<Refund>());
    }

    [Theory]
    [InlineData("PLACED", 50)]
    [InlineData("DELIVERED", 100)]
    [InlineData("CANCELED_BY_CUSTOMER", 100)]
    [InlineData("REJECTED", 100)]
    [InlineData("EXPIRED", 100)]
    public async Task Partial_or_terminal_order_refunds_keep_working(string status, long amount)
    {
        var payment = Paid();
        var order = Order(payment, status);
        var result = await Handler(payment, order).Handle(Request(order.OrderId, true, amount), CancellationToken.None);
        result.IsSuccess.ShouldBeTrue();
        _store.Received(1).Add(Arg.Is<Refund>(refund => refund.PaymentId == payment.Id && refund.AmountToman == amount));
    }

    [Fact]
    public async Task Full_cash_refund_is_rejected_before_the_cash_refund_provider()
    {
        var payment = Paid();
        var order = Order(payment, "PLACED");
        _cash.FindAsync(order.OrderId, null, Arg.Any<CancellationToken>())
            .Returns(new CashPaymentOrder(order.OrderId, "1", "cash_due", 100, Now));

        var result = await Handler(payment, order).Handle(Request(order.OrderId, true, 100), CancellationToken.None);

        result.Error.Code.ShouldBe("ORDER_NOT_CANCELED");
        await _cashRefunds.DidNotReceive().RefundAsync(Arg.Any<CashRefundRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Duplicate_has_its_own_refund_action_and_never_refunds_the_applied_payment()
    {
        var duplicate = Paid();
        var order = Order(duplicate, "PLACED") with { AppliedPaymentId = Ids.New() };
        var handler = Handler(duplicate, order);
        var row = new AdminPaymentPresenter(_payments, _gateways).Online(new AdminPaymentCandidate(duplicate, 0, 0), order);

        row.Actions.ShouldContain("REFUND");
        var result = await handler.Handle(Request(duplicate.Id, false, 100), CancellationToken.None);
        result.IsSuccess.ShouldBeTrue();
        _store.Received(1).Add(Arg.Is<Refund>(refund => refund.PaymentId == duplicate.Id && refund.Status == RefundStatus.ManualRequired));
        _store.DidNotReceive().Add(Arg.Is<Refund>(refund => refund.PaymentId == order.AppliedPaymentId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Applied_or_ambiguous_paid_order_cannot_be_refunded_by_payment_id(bool hasAppliedId)
    {
        var payment = Paid();
        var order = Order(payment, "PLACED") with { AppliedPaymentId = hasAppliedId ? payment.Id : null };
        var result = await Handler(payment, order).Handle(Request(payment.Id, false, 100), CancellationToken.None);
        result.Error.Code.ShouldBe("NOT_REFUNDABLE");
        _store.DidNotReceive().Add(Arg.Any<Refund>());
    }

    [Fact]
    public async Task Amount_mismatch_without_actual_received_amount_has_no_refund_action()
    {
        var payment = Payment.Initiate(Ids.New(), Ids.New(), 100, "zibal", Now.AddMinutes(15), Now);
        payment.Attach("fixture");
        payment.Succeed(new GatewayVerification(true, 900, null, null), Now).IsFailure.ShouldBeTrue();
        var row = new AdminPaymentPresenter(_payments, _gateways).Online(new AdminPaymentCandidate(payment, 0, 0), null);
        row.Actions.ShouldNotContain("REFUND");
        row.RefundableAmount.ShouldBe(0);
        var order = Order(payment, "DELIVERED") with { AppliedPaymentId = Ids.New() };
        var result = await Handler(payment, order).Handle(Request(payment.Id, false, 90), CancellationToken.None);
        result.Error.Code.ShouldBe("NOT_REFUNDABLE");
        _store.DidNotReceive().Add(Arg.Any<Refund>());
    }

    private AdminRefundRequestHandler Handler(Payment payment, OrderPaymentView order)
    {
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(default, default).ReturnsForAnyArgs(new AdminCityScope(null));
        var confirmation = Substitute.For<IAdminRiskConfirmation>();
        confirmation.VerifyAsync(default, default!, default).ReturnsForAnyArgs(Result.Success());
        _orders.GetAsync(default!, default).ReturnsForAnyArgs([order]);
        _payments.FindAsync(payment.Id, Arg.Any<CancellationToken>()).Returns(new AdminPaymentCandidate(payment, 0, 0));
        _store.LockPaymentAsync(payment.Id, Arg.Any<CancellationToken>()).Returns(payment);
        var gateway = Substitute.For<IPaymentGateway>();
        gateway.SupportsRefund.Returns(true);
        gateway.SupportsPartialRefund.Returns(true);
        _gateways.Find(payment.Kind).Returns(gateway);
        return new(scopes, confirmation, _payments, _orders, _cash, _store, _cashRefunds,
            new AdminPaymentPresenter(_payments, _gateways), new FakeTimeProvider(Now));
    }

    private static RequestAdminRefund Request(Guid id, bool byOrder, long amount)
        => new(Ids.New(), id, byOrder, Ids.New(), new(amount, "LOGHMECHI", "quality", null,
            "Refund requested by customer", Ids.New().ToString("N")), null);

    private static OrderPaymentView Order(Payment payment, string status)
        => new(payment.OrderId!.Value, status, "paid", payment.CustomerUserId, 100, null, AppliedPaymentId: payment.Id, GrossTotal: 100);

    private static Payment Paid()
    {
        var payment = Payment.Initiate(Ids.New(), Ids.New(), 100, "zibal", Now.AddMinutes(15), Now);
        payment.Attach("fixture");
        payment.Succeed(new GatewayVerification(true, 1000, null, null), Now).IsSuccess.ShouldBeTrue();
        return payment;
    }
}
