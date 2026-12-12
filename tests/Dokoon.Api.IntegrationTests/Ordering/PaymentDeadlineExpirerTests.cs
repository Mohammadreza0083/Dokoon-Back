using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class PaymentDeadlineExpirerTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, OrderStatus.Expired, "pending")]
    [InlineData(true, OrderStatus.PaymentFailed, "failed")]
    public async Task An_unpaid_order_reaches_its_payment_deadline(bool previousFailure, OrderStatus expected, string paymentStatus)
    {
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        await using var api = WithClock(clock);
        var id = await SeedPendingOrderAsync(clock.GetUtcNow());
        if (previousFailure)
        {
            await api.Services.GetRequiredService<IOutboxPublisher>().PublishAsync(
                new PaymentFailed(Ids.New(), clock.GetUtcNow(), Ids.New(), id, "not_paid"), Ct);
        }

        clock.Advance(TimeSpan.FromMinutes(15));
        await RunExpirerAsync(api);

        await using var db = OrderingDbContext.Create(fx.AppConnection);
        var order = await db.Orders.SingleAsync(row => row.Id == id, Ct);
        order.Status.ShouldBe(expected);
        order.PaymentStatus.ShouldBe(paymentStatus);
    }

    [Fact]
    public async Task A_payment_success_after_expiration_leaves_the_order_expired_and_publishes_an_orphan()
    {
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        await using var api = WithClock(clock);
        var id = await SeedPendingOrderAsync(clock.GetUtcNow());
        clock.Advance(TimeSpan.FromMinutes(15));
        await RunExpirerAsync(api);
        clock.Advance(TimeSpan.FromSeconds(1));
        var paymentId = Ids.New();

        await api.Services.GetRequiredService<IOutboxPublisher>().PublishAsync(
            new PaymentSucceeded(Ids.New(), clock.GetUtcNow(), paymentId, id, 220_000, "zibal"), Ct);

        await using var db = OrderingDbContext.Create(fx.AppConnection);
        var order = await db.Orders.SingleAsync(row => row.Id == id, Ct);
        order.Status.ShouldBe(OrderStatus.Expired);
        order.PaidPaymentId.ShouldBeNull();
        var typeName = OutboxMessage.TypeNameOf(typeof(OrderPaymentOrphaned));
        var events = await db.Set<OutboxMessage>().Where(row => row.Type == typeName).Select(row => row.Payload).ToListAsync(Ct);
        events.Where(payload => payload.Contains(paymentId.ToString(), StringComparison.OrdinalIgnoreCase))
            .ShouldHaveSingleItem().ShouldContain(id.ToString());
    }

    private StackApiFactory WithClock(FakeTimeProvider clock)
        => fx.CreatePaymentApi(configureServices: services =>
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));

    private static async Task RunExpirerAsync(StackApiFactory api)
    {
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PaymentDeadlineExpirer>().RunOnceAsync(Ct);
    }

    private async Task<Guid> SeedPendingOrderAsync(DateTimeOffset now)
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        var number = await db.Database.SqlQuery<long>($"SELECT nextval('ordering.order_number_seq') AS \"Value\"").SingleAsync(Ct);
        var order = Order.Place(new OrderPlacement(number.ToString(System.Globalization.CultureInfo.InvariantCulture),
            checkout.CustomerId, checkout.Restaurant.Id, checkout.Restaurant.Name, checkout.Restaurant.Location, 0,
            new OrderAddress(checkout.AddressId, "Home", OrderingTestData.AddressText, null, null,
                checkout.City.At(0.05, 0.05), checkout.City.CityId),
            "Sara", OrderingTestData.RecipientPhone, "self",
            [new(checkout.FoodId, "Pizza", 2, 100_000, 200_000, [])],
            200_000, 20_000, 0, 220_000, 20, 30, null, now, now.AddMinutes(10), "online", PaymentDeadline: now.AddMinutes(15)));

        db.Orders.Add(order);
        await db.SaveChangesAsync(Ct);
        return order.Id;
    }
}
