using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Content.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Serilog.Events;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class RefundTriggerTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly RefundTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Restaurant_rejection_creates_one_manual_refund_and_one_alert()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var (order, payment) = await _data.PaidOrderAsync(checkout, Ct);

        await _data.RejectAsync(manager, order.Id, Ct);

        var refund = await _data.WaitForManualRefundAsync(order.Id, Ct);
        CheckRefund(refund, order, payment, "rejected");
        await RefundTestData.EventuallyAsync(() => Task.FromResult(
            RefundTestData.Alerts(fx.Api.Logs, "refund_manual", refund.Id, payment.Id).Any()), Ct);
        RefundTestData.Alerts(fx.Api.Logs, "refund_manual", refund.Id, payment.Id).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Admin_completion_changes_the_customers_payment_status_to_refunded()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var (order, _) = await _data.PaidOrderAsync(checkout, Ct);
        await _data.RejectAsync(manager, order.Id, Ct);
        var refund = await _data.WaitForManualRefundAsync(order.Id, Ct);
        var (admin, adminId) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, "payments.manage");
        using var signedInAdmin = admin;
        fx.Api.Services.GetRequiredService<IOptions<AdminPanelOptions>>().Value.Assignments[adminId.ToString()] = new()
        {
            Role = "city",
            CityId = checkout.City.CityId,
            Name = "Test finance",
            Email = $"{adminId:N}@example.test",
        };

        using var response = await admin.PostAsJsonAsync($"/v1/admin/payments/refunds/{refund.Id}/complete",
            new { bankReference = "BANK1234" }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var detail = await RefundTestData.WaitForOrderAsync(customer, order.Id, "REJECTED", "refunded", Ct);
        detail.GetProperty("paymentStatus").GetString().ShouldBe("refunded");
    }

    [Fact]
    public async Task Customer_cancellation_while_placed_creates_a_refund()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var (order, payment) = await _data.PaidOrderAsync(checkout, Ct);

        using var response = await customer.PostAsJsonAsync($"/v1/orders/{order.Id}/cancel", new { reasonId = "mistake" }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var refund = await _data.WaitForManualRefundAsync(order.Id, Ct);
        CheckRefund(refund, order, payment, "canceled");
    }

    [Fact]
    public async Task Accept_deadline_expiry_creates_a_refund()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var (order, payment) = await _data.PaidOrderAsync(checkout, Ct);
        using var worker = ActivatorUtilities.CreateInstance<AcceptDeadlineExpirer>(fx.Api.Services,
            new FakeTimeProvider(order.AcceptDeadline));

        await worker.RunOnceAsync(Ct);

        await RefundTestData.WaitForOrderAsync(customer, order.Id, "EXPIRED", "paid", Ct);
        var refund = await _data.WaitForManualRefundAsync(order.Id, Ct);
        CheckRefund(refund, order, payment, "expired");
    }

    [Fact]
    public async Task Payment_settled_after_order_expiry_creates_an_orphan_refund()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var now = fx.Api.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var order = await _data.OnlineOrderAsync(checkout, now.AddMinutes(-20), Ct, expireAt: now);
        await _data.WaitForOrderEventAsync<OrderExpired>(order.Id, Ct);

        var payment = await _data.SucceedPaymentAsync(order, now, Ct);

        await _data.WaitForOrderEventAsync<OrderPaymentOrphaned>(order.Id, Ct);
        var refund = await _data.WaitForManualRefundAsync(order.Id, Ct);
        CheckRefund(refund, order, payment, "orphan");
        using var detail = await customer.GetAsync($"/v1/orders/{order.Id}", Ct);
        detail.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(detail, Ct)).GetProperty("status").GetString().ShouldBe("EXPIRED");
    }

    [Fact]
    public async Task Rejecting_a_cash_order_does_not_create_a_refund()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var now = fx.Api.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var order = await PersistedOrderTestData.SeedAsync(fx, checkout, OrderStatus.Placed, now, Ct);

        await _data.RejectAsync(manager, order.Id, Ct);

        await _data.WaitForOrderEventAsync<OrderStatusChanged>(order.Id, Ct);
        (await _data.RefundsForOrderAsync(order.Id, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Repeated_rejection_events_create_only_one_refund_for_the_payment()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var (order, payment) = await _data.PaidOrderAsync(checkout, Ct);
        await _data.RejectAsync(manager, order.Id, Ct);
        var rejection = await _data.WaitForOrderEventAsync<OrderStatusChanged>(order.Id, Ct, value => value.Status == "REJECTED");
        var publisher = fx.Api.Services.GetRequiredService<IOutboxPublisher>();

        await publisher.PublishAsync(rejection, Ct);
        await publisher.PublishAsync(rejection with { EventId = Ids.New() }, Ct);

        var refund = (await _data.RefundsForOrderAsync(order.Id, Ct)).ShouldHaveSingleItem();
        refund.PaymentId.ShouldBe(payment.Id);
        refund.Reason.ShouldBe("rejected");
    }

    [Fact]
    public async Task Pickup_replay_and_subsequent_rejection_reserve_only_the_original_payment()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var (order, payment) = await _data.PaidOrderAsync(checkout, Ct);
        var publisher = fx.Api.Services.GetRequiredService<IOutboxPublisher>();
        var now = fx.Api.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var pickup = new OrderPickupRefundRequested(Ids.New(), now, order.Id, payment.Id, 100);
        await Task.WhenAll(publisher.PublishAsync(pickup, Ct),
            publisher.PublishAsync(pickup with { EventId = Ids.New() }, Ct));
        (await _data.RefundsForOrderAsync(order.Id, Ct)).ShouldHaveSingleItem().AmountToman.ShouldBe(100L);

        await _data.RejectAsync(manager, order.Id, Ct);
        await RefundTestData.EventuallyAsync(async () =>
            (await _data.RefundsForOrderAsync(order.Id, Ct)).Count == 2, Ct);
        var refunds = await _data.RefundsForOrderAsync(order.Id, Ct);
        refunds.Sum(value => value.AmountToman).ShouldBe(payment.AmountToman);
    }

    private static void CheckRefund(Refund refund, Order order, Payment payment, string reason)
    {
        refund.OrderId.ShouldBe(order.Id);
        refund.PaymentId.ShouldBe(payment.Id);
        refund.AmountToman.ShouldBe(order.Total);
        refund.Reason.ShouldBe(reason);
        refund.Status.ShouldBe(RefundStatus.ManualRequired);
    }
}

internal sealed class RefundTestData(ApiStackFixture fx)
{
    private static readonly JsonSerializerOptions EventJson = new(JsonSerializerDefaults.Web);

    internal async Task<(Order Order, Payment Payment)> PaidOrderAsync(CheckoutFixture checkout, CancellationToken ct)
    {
        var now = fx.Api.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var order = await OnlineOrderAsync(checkout, now, ct);
        var payment = await SucceedPaymentAsync(order, now.AddSeconds(1), ct);
        await WaitForOrderAsync(checkout.Customer, order.Id, "PLACED", "paid", ct);
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        return (await db.Orders.AsNoTracking().SingleAsync(value => value.Id == order.Id, ct), payment);
    }

    internal async Task<Order> OnlineOrderAsync(CheckoutFixture checkout, DateTimeOffset placedAt, CancellationToken ct,
        DateTimeOffset? expireAt = null)
    {
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        var number = await db.Database.SqlQuery<long>($"SELECT nextval('ordering.order_number_seq') AS \"Value\"").SingleAsync(ct);
        var itemsTotal = OrderingTestData.FoodPrice * 2;
        var order = Order.Place(new OrderPlacement(number.ToString(CultureInfo.InvariantCulture),
            checkout.CustomerId, checkout.Restaurant.Id, checkout.Restaurant.Name, checkout.Restaurant.Location, 0,
            new OrderAddress(checkout.AddressId, "Home", OrderingTestData.AddressText, null, null, checkout.City.At(0.05, 0.05),
                checkout.City.CityId),
            "Sara", OrderingTestData.RecipientPhone, "self",
            [new(checkout.FoodId, "Pizza", 2, OrderingTestData.FoodPrice, itemsTotal, [])],
            itemsTotal, 20_000L, 0, itemsTotal + 20_000L, 20, 30, null, placedAt, placedAt.AddMinutes(10),
            PayMethod: "online", PaymentDeadline: placedAt.AddMinutes(15)));
        order.Status.ShouldBe(OrderStatus.PendingPayment);
        if (expireAt is { } now)
            order.ExpirePayment(now).IsSuccess.ShouldBeTrue();

        db.Orders.Add(order);
        await db.SaveChangesAsync(ct);
        return order;
    }

    internal async Task<Payment> SucceedPaymentAsync(Order order, DateTimeOffset paidAt, CancellationToken ct)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        var expiresAt = order.PaymentDeadline ?? throw new InvalidOperationException("The online order has no payment deadline.");
        var payment = Payment.Initiate(order.Id, order.CustomerUserId, order.Total, "zibal", expiresAt, order.PlacedAt);
        payment.Attach(Ids.New().ToString("N"));
        payment.Succeed(new GatewayVerification(true, order.Total * 10, "BANK1234", null), paidAt).IsSuccess.ShouldBeTrue();
        db.Set<Payment>().Add(payment);
        // Persisting this aggregate publishes PaymentSucceeded through the Payments outbox.
        await db.SaveChangesAsync(ct);
        return payment;
    }

    internal async Task<List<Refund>> RefundsForOrderAsync(Guid orderId, CancellationToken ct)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        return await db.Set<Refund>().AsNoTracking().Where(refund => refund.OrderId == orderId).ToListAsync(ct);
    }

    internal async Task RejectAsync(HttpClient manager, Guid orderId, CancellationToken ct)
    {
        await using var db = ContentDbContext.Create(fx.AppConnection);
        var reason = RejectReason.Create("Busy kitchen " + Ids.New().ToString("N")[..8], 1);
        db.RejectReasons.Add(reason);
        await db.SaveChangesAsync(ct);
        using var response = await manager.PostAsJsonAsync($"/v1/r/orders/{orderId}/reject", new { reasonId = reason.Id }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    internal async Task<Refund> WaitForManualRefundAsync(Guid orderId, CancellationToken ct)
    {
        List<Refund> refunds = [];
        await EventuallyAsync(async () =>
        {
            refunds = await RefundsForOrderAsync(orderId, ct);
            return refunds.Any(refund => refund.Status == RefundStatus.ManualRequired);
        }, ct, timeout: TimeSpan.FromSeconds(45));
        return refunds.ShouldHaveSingleItem();
    }

    internal static async Task<JsonElement> WaitForOrderAsync(HttpClient customer, Guid orderId, string status, string paymentStatus,
        CancellationToken ct)
    {
        JsonElement detail = default;
        await EventuallyAsync(async () =>
        {
            using var response = await customer.GetAsync($"/v1/orders/{orderId}", ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            detail = await OrderingTestData.JsonAsync(response, ct);
            return detail.GetProperty("status").GetString() == status && detail.GetProperty("paymentStatus").GetString() == paymentStatus;
        }, ct);
        return detail;
    }

    internal async Task<TEvent> WaitForOrderEventAsync<TEvent>(Guid orderId, CancellationToken ct, Func<TEvent, bool>? matches = null)
        where TEvent : class, IDomainEvent
    {
        var type = OutboxMessage.TypeNameOf(typeof(TEvent));
        TEvent? observed = null;
        await EventuallyAsync(async () =>
        {
            await using var db = OrderingDbContext.Create(fx.AppConnection);
            var payloads = await db.Set<OutboxMessage>().AsNoTracking()
                .Where(row => row.Type == type && row.ProcessedAt != null).Select(row => row.Payload).ToListAsync(ct);
            observed = payloads.Where(payload => payload.Contains(orderId.ToString(), StringComparison.OrdinalIgnoreCase))
                .Select(payload => JsonSerializer.Deserialize<TEvent>(payload, EventJson).ShouldNotBeNull())
                .SingleOrDefault(value => matches is null || matches(value));
            return observed is not null;
        }, ct);
        return observed.ShouldNotBeNull();
    }

    internal static async Task EventuallyAsync(Func<Task<bool>> condition, CancellationToken ct, TimeSpan? timeout = null)
    {
        var limit = timeout ?? TimeSpan.FromSeconds(10);
        var start = TimeProvider.System.GetTimestamp();
        do
        {
            if (await condition())
                return;
            await Task.Delay(TimeSpan.FromMilliseconds(100), ct);
        }
        while (TimeProvider.System.GetElapsedTime(start) < limit);

        (await condition()).ShouldBeTrue($"the expected condition should be observed within {limit.TotalSeconds} seconds");
    }

    internal static IEnumerable<LogEvent> Alerts(CollectingSink sink, string code, params Guid[] subjectIds)
        => sink.Events.Where(entry => entry.Level == LogEventLevel.Warning
            && entry.Properties.TryGetValue("EventId", out var eventId)
            && eventId is StructureValue structure
            && structure.Properties.Any(property => property.Name == "Id" && property.Value is ScalarValue { Value: 9100 })
            && entry.Properties.Values.OfType<ScalarValue>().Any(value => Equals(value.Value, code))
            && entry.Properties.Values.OfType<ScalarValue>().Any(value => value.Value is Guid id && subjectIds.Contains(id)));
}
