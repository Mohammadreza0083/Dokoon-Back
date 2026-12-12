using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Application.Refunds;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class ReconciliationTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const long Amount = 125_000L;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Paid_unverified_payment_from_yesterday_is_recovered()
    {
        var day = new DateOnly(2026, 12, 1);
        var order = View("PENDING_PAYMENT", "pending");
        var gateway = new ReconciliationGateway(GatewayPaymentState.PaidUnverified);
        await using var api = Api(day, order, gateway);
        var payment = await SeedPaymentAsync(api.Services, order, day, succeeded: false);

        var report = await RunAsync(api.Services, day);

        report.Recovered.ShouldBe(1);
        report.RefundsCreated.ShouldBe(0);
        report.Mismatches.ShouldBe(0);
        gateway.InquiryCalls.ShouldBeGreaterThanOrEqualTo(1);
        gateway.VerifyCalls.ShouldBe(1);
        (await StatusAsync(api.Services, payment.Id)).ShouldBe(PaymentStatus.Succeeded);
    }

    [Fact]
    public async Task Successful_payment_for_an_expired_order_gets_an_orphan_refund()
    {
        var day = new DateOnly(2026, 12, 2);
        var order = View("EXPIRED", "paid");
        var gateway = new ReconciliationGateway(GatewayPaymentState.Verified);
        await using var api = Api(day, order, gateway);
        var payment = await SeedPaymentAsync(api.Services, order, day, succeeded: true);

        var report = await RunAsync(api.Services, day);

        report.Recovered.ShouldBe(0);
        report.RefundsCreated.ShouldBe(1);
        report.Mismatches.ShouldBe(0);
        await using var scope = api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        var refund = await db.Set<Refund>().AsNoTracking().SingleAsync(value => value.PaymentId == payment.Id, Ct);
        refund.OrderId.ShouldBe(order.OrderId);
        refund.Reason.ShouldBe("orphan");
        refund.AmountToman.ShouldBe(Amount);
    }

    [Fact]
    public async Task Reversed_gateway_payment_produces_a_mismatch_alert_and_stays_succeeded()
    {
        var day = new DateOnly(2026, 12, 3);
        var order = View("DELIVERED", "paid");
        var gateway = new ReconciliationGateway(GatewayPaymentState.Reversed);
        await using var api = Api(day, order, gateway);
        var payment = await SeedPaymentAsync(api.Services, order, day, succeeded: true);

        var report = await RunAsync(api.Services, day);

        report.Recovered.ShouldBe(0);
        report.RefundsCreated.ShouldBe(0);
        report.Mismatches.ShouldBe(1);
        RefundTestData.Alerts(fx.Api.Logs, "gateway_mismatch", payment.Id).ShouldHaveSingleItem();
        (await StatusAsync(api.Services, payment.Id)).ShouldBe(PaymentStatus.Succeeded);
    }

    [Fact]
    public async Task Running_reconciliation_twice_for_the_same_day_has_no_second_effect()
    {
        var day = new DateOnly(2026, 12, 4);
        var order = View("DELIVERED", "paid");
        var gateway = new ReconciliationGateway(GatewayPaymentState.Reversed);
        await using var api = Api(day, order, gateway);
        var payment = await SeedPaymentAsync(api.Services, order, day, succeeded: true);
        var first = await RunAsync(api.Services, day);
        first.Mismatches.ShouldBe(1);
        var inquiries = gateway.InquiryCalls;
        inquiries.ShouldBeGreaterThanOrEqualTo(1);

        await using (var scope = api.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ReconcileCommand(day), Ct);

        gateway.InquiryCalls.ShouldBe(inquiries);
        RefundTestData.Alerts(fx.Api.Logs, "gateway_mismatch", payment.Id).ShouldHaveSingleItem();
        await using var read = api.Services.CreateAsyncScope();
        var db = read.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        var runs = await db.Database.SqlQuery<long>(
            $"SELECT count(*) AS \"Value\" FROM payments.reconciliation_runs WHERE day = {day}").SingleAsync(Ct);
        runs.ShouldBe(1);
    }

    private WebApplicationFactory<Program> Api(DateOnly day, OrderPaymentView order, ReconciliationGateway gateway)
    {
        var clock = new FakeTimeProvider(AtNoon(day.AddDays(1)));
        return fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            // Drive the command directly so the attempt expirer and scheduled job cannot race its input.
            services.RemoveAll<IHostedService>();
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            services.RemoveAll<IPaymentGateway>();
            services.AddSingleton<IPaymentGateway>(gateway);
            services.RemoveAll<IOrderPaymentView>();
            services.AddSingleton<IOrderPaymentView>(new OneOrderView(order));
        }));
    }

    private static async Task<ReconciliationReport> RunAsync(IServiceProvider services, DateOnly day)
    {
        await using var scope = services.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ReconcileCommand(day), Ct);
        result.IsSuccess.ShouldBeTrue();
        result.Value.Day.ShouldBe(day);
        return result.Value;
    }

    private static OrderPaymentView View(string status, string paymentStatus) =>
        new(Ids.New(), status, paymentStatus, Ids.New(), Amount, null);

    private static DateTimeOffset AtNoon(DateOnly day) => new(day, new TimeOnly(12, 0), TimeSpan.Zero);

    private static async Task<Payment> SeedPaymentAsync(IServiceProvider services, OrderPaymentView order, DateOnly day, bool succeeded)
    {
        var created = AtNoon(day);
        var payment = Payment.Initiate(order.OrderId, order.CustomerUserId, Amount, "zarinpal", created.AddMinutes(15), created);
        payment.Attach(Ids.New().ToString("N"));
        if (succeeded)
        {
            payment.Succeed(new GatewayVerification(true, Amount * 10, "BANK1234", null), created.AddMinutes(1)).IsSuccess.ShouldBeTrue();
            payment.ClearDomainEvents();
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        db.Set<Payment>().Add(payment);
        await db.SaveChangesAsync(Ct);
        return payment;
    }

    private static async Task<PaymentStatus> StatusAsync(IServiceProvider services, Guid paymentId)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        return await db.Set<Payment>().Where(payment => payment.Id == paymentId).Select(payment => payment.Status).SingleAsync(Ct);
    }

    private sealed class OneOrderView(OrderPaymentView order) : IOrderPaymentView
    {
        public Task<IReadOnlyList<OrderPaymentView>> GetAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<OrderPaymentView>>(orderIds.Contains(order.OrderId) ? [order] : []);
    }

    private sealed class ReconciliationGateway(GatewayPaymentState state) : IPaymentGateway
    {
        public string Kind => "zarinpal";
        public bool IsConfigured => true;
        public bool SupportsRefund => false;
        public int InquiryCalls { get; private set; }
        public int VerifyCalls { get; private set; }

        public Task<Result<GatewayInquiry>> InquireAsync(string providerRef, long amountRial, CancellationToken ct)
        {
            InquiryCalls++;
            amountRial.ShouldBe(Amount * 10);
            return Task.FromResult(Result<GatewayInquiry>.Success(new GatewayInquiry(state, amountRial)));
        }

        public Task<Result<GatewayVerification>> VerifyAsync(GatewayVerifyRequest request, CancellationToken ct)
        {
            VerifyCalls++;
            request.AmountRial.ShouldBe(Amount * 10);
            return Task.FromResult(Result<GatewayVerification>.Success(
                new GatewayVerification(true, request.AmountRial, "BANK1234", null)));
        }

        public Task<Result<GatewayStart>> StartAsync(GatewayStartRequest request, CancellationToken ct) => throw new NotSupportedException();

        public GatewayCallback? ParseCallback(IReadOnlyDictionary<string, string> query) => throw new NotSupportedException();

        public Task<Result<GatewayRefundResult>> RefundAsync(GatewayRefundRequest request, CancellationToken ct) => throw new NotSupportedException();
    }
}
