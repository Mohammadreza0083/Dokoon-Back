using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.Modules.Promotions.Infrastructure;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Api.IntegrationTests.Promotions;

public sealed class PromoReleaseTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("REJECTED")]
    [InlineData("PAYMENT_FAILED")]
    [InlineData("CANCELED_BY_CUSTOMER")]
    [InlineData("EXPIRED")]
    public async Task Failed_order_events_release_quota_and_can_be_retried(string status)
    {
        var data = new PromotionTestData(fx);
        var code = status.Replace('_', '-');
        await data.PromoAsync(code, Ct, total: 1);
        var ctx = new PromoContext(Ids.New(), Ids.New(), Ids.New(), 100_000, false);
        var orderId = Ids.New();
        var eventId = Ids.New();
        var now = TimeProvider.System.GetUtcNow();
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        (await services.GetRequiredService<IPromoReservations>().ReserveAsync(code, orderId, ctx, Ct)).IsSuccess.ShouldBeTrue();

        await ReleaseAsync();
        await ReleaseAsync();

        await using var db = data.Db();
        (await db.PromoReservations.SingleAsync(r => r.OrderId == orderId, Ct)).Status.ShouldBe("released");
        (await services.GetRequiredService<IPromoEvaluator>().EvaluateAsync(code, ctx, Ct)).Status.ShouldBe("ok");

        Task ReleaseAsync() => status switch
        {
            "CANCELED_BY_CUSTOMER" => services.GetServices<IIntegrationEventConsumer<OrderCanceled>>()
                .Single(c => c.GetType().Namespace!.Contains(".Promotions.", StringComparison.Ordinal))
                .HandleAsync(new OrderCanceled(eventId, now, orderId, ctx.RestaurantId, ctx.CustomerUserId, "customer", "test"), Ct),
            "EXPIRED" => services.GetServices<IIntegrationEventConsumer<OrderExpired>>()
                .Single(c => c.GetType().Namespace!.Contains(".Promotions.", StringComparison.Ordinal))
                .HandleAsync(new OrderExpired(eventId, now, orderId, ctx.RestaurantId, ctx.CustomerUserId), Ct),
            _ => services.GetServices<IIntegrationEventConsumer<OrderStatusChanged>>()
                .Single(c => c.GetType().Namespace!.Contains(".Promotions.", StringComparison.Ordinal))
                .HandleAsync(new OrderStatusChanged(eventId, now, orderId, ctx.RestaurantId, ctx.CustomerUserId, status, 10, 20), Ct),
        };
    }

    [Fact]
    public async Task Sweeper_releases_a_reservation_without_an_order_after_the_grace_period()
    {
        var data = new PromotionTestData(fx);
        await data.PromoAsync("ORPHAN", Ct);
        var orderId = Ids.New();
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var ctx = new PromoContext(Ids.New(), Ids.New(), Ids.New(), 100_000, false);
        (await services.GetRequiredService<IPromoReservations>().ReserveAsync("ORPHAN", orderId, ctx, Ct)).IsSuccess.ShouldBeTrue();
        await using var db = data.Db();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var job = new ReservationSweeper(db, services.GetRequiredService<IOrderPaymentView>(),
            Microsoft.Extensions.Options.Options.Create(new PromotionsOptions { ReservationSweepMinutes = 60 }), clock);
        await job.RunOnceAsync(Ct);
        (await db.PromoReservations.AsNoTracking().SingleAsync(r => r.OrderId == orderId, Ct)).Status.ShouldBe("reserved");
        clock.Advance(TimeSpan.FromMinutes(61));
        await job.RunOnceAsync(Ct);
        (await db.PromoReservations.AsNoTracking().SingleAsync(r => r.OrderId == orderId, Ct)).Status.ShouldBe("released");
    }
}
