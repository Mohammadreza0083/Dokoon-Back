using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Ordering.IntegrationTests;

public sealed class AcceptDeadlineExpirerTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly OrderingTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Expirer_acts_at_the_deadline_and_leaves_other_orders_alone()
    {
        var fixture = await _data.CheckoutAsync(Ct);
        var now = TimeProvider.System.GetUtcNow().AddDays(1);
        var clock = new FakeTimeProvider(now);
        var placed = now.AddMinutes(-10);
        var due = await PersistedOrderTestData.SeedAsync(fx, fixture, OrderStatus.Placed, placed, Ct, deadline: now);
        var future = await PersistedOrderTestData.SeedAsync(fx, fixture, OrderStatus.Placed, placed, Ct, deadline: now.AddSeconds(1));
        var accepted = await PersistedOrderTestData.SeedAsync(fx, fixture, OrderStatus.Preparing, placed, Ct, deadline: now);
        using var worker = ActivatorUtilities.CreateInstance<AcceptDeadlineExpirer>(fx.Api.Services, clock);

        await worker.RunOnceAsync(Ct);

        (await StatusOfAsync(due.Id)).ShouldBe(OrderStatus.Expired);
        (await StatusOfAsync(future.Id)).ShouldBe(OrderStatus.Placed);
        (await StatusOfAsync(accepted.Id)).ShouldBe(OrderStatus.Preparing);
        await using (var db = OrderingDbContext.Create(fx.AppConnection))
        {
            (await db.Database.SqlQuery<long>($"SELECT count(*) AS \"Value\" FROM ordering.order_events WHERE order_id = {due.Id}")
                .SingleAsync(Ct)).ShouldBe(2);
            var eventType = OutboxMessage.TypeNameOf(typeof(OrderExpired));
            var payloads = await db.Set<OutboxMessage>().Where(message => message.Type == eventType).Select(message => message.Payload).ToListAsync(Ct);
            payloads.Count(payload => payload.Contains(due.Id.ToString(), StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
        }

        clock.Advance(TimeSpan.FromSeconds(1));
        await worker.RunOnceAsync(Ct);
        (await StatusOfAsync(future.Id)).ShouldBe(OrderStatus.Expired);
    }

    [Fact]
    public async Task Expiry_and_accept_from_separate_transactions_cannot_both_commit()
    {
        var fixture = await _data.CheckoutAsync(Ct);
        var now = TimeProvider.System.GetUtcNow().AddDays(1);
        var order = await PersistedOrderTestData.SeedAsync(fx, fixture, OrderStatus.Placed, now.AddMinutes(-10), Ct, deadline: now);
        await using var acceptDb = OrderingDbContext.Create(fx.AppConnection);
        await using var expireDb = OrderingDbContext.Create(fx.AppConnection);
        await using var acceptTransaction = await acceptDb.Database.BeginTransactionAsync(Ct);
        await using var expireTransaction = await expireDb.Database.BeginTransactionAsync(Ct);
        var accepting = await acceptDb.Set<Order>().SingleAsync(value => value.Id == order.Id, Ct);
        var expiring = await expireDb.Set<Order>().SingleAsync(value => value.Id == order.Id, Ct);
        accepting.Accept(20, 5, now.AddMilliseconds(-1)).IsSuccess.ShouldBeTrue();
        expiring.Expire(now).IsSuccess.ShouldBeTrue();

        await expireDb.SaveChangesAsync(Ct);
        await expireTransaction.CommitAsync(Ct);

        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => acceptDb.SaveChangesAsync(Ct));
        await acceptTransaction.RollbackAsync(Ct);
        (await StatusOfAsync(order.Id)).ShouldBe(OrderStatus.Expired);
    }

    [Fact]
    public async Task Worker_skips_a_row_accepted_after_it_was_loaded_and_expires_the_other_row()
    {
        var fixture = await _data.CheckoutAsync(Ct);
        var now = TimeProvider.System.GetUtcNow().AddDays(1);
        var target = await PersistedOrderTestData.SeedAsync(fx, fixture, OrderStatus.Placed, now.AddMinutes(-10), Ct, deadline: now);
        var other = await PersistedOrderTestData.SeedAsync(fx, fixture, OrderStatus.Placed, now.AddMinutes(-9), Ct, deadline: now);
        var interceptor = new ConcurrentAcceptInterceptor(fx.AppConnection, target.Id, now.AddMilliseconds(-1));
        await using var provider = fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var options = new DbContextOptionsBuilder<OrderingDbContext>()
                .UseDokoonPostgres(fx.AppConnection, OrderingDbContext.SchemaName, typeof(OrderingDbContext).Assembly)
                .AddInterceptors(interceptor)
                .Options;
            services.RemoveAll<OrderingDbContext>();
            services.AddScoped(_ => new OrderingDbContext(options));
        }));
        using var worker = ActivatorUtilities.CreateInstance<AcceptDeadlineExpirer>(provider.Services, new FakeTimeProvider(now));

        await worker.RunOnceAsync(Ct);

        interceptor.AcceptedConcurrently.ShouldBeTrue();
        (await StatusOfAsync(target.Id)).ShouldBe(OrderStatus.Preparing);
        (await StatusOfAsync(other.Id)).ShouldBe(OrderStatus.Expired);
    }

    private sealed class ConcurrentAcceptInterceptor(string connection, Guid targetId, DateTimeOffset acceptedAt)
        : SaveChangesInterceptor
    {
        public bool AcceptedConcurrently { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (AcceptedConcurrently || eventData.Context is not OrderingDbContext worker
                || !worker.ChangeTracker.Entries<Order>().Any(entry =>
                    entry.Entity.Id == targetId && entry.Entity.Status == OrderStatus.Expired))
                return result;

            await using var acceptingDb = OrderingDbContext.Create(connection);
            acceptingDb.Database.SetCommandTimeout(10);
            var order = await acceptingDb.Set<Order>().SingleAsync(order => order.Id == targetId, cancellationToken);
            order.Accept(20, 5, acceptedAt).IsSuccess.ShouldBeTrue();
            await acceptingDb.SaveChangesAsync(cancellationToken);
            AcceptedConcurrently = true;
            return result;
        }
    }

    private async Task<OrderStatus> StatusOfAsync(Guid id)
    {
        await using var db = OrderingDbContext.Create(fx.AppConnection);
        return await db.Set<Order>().Where(order => order.Id == id).Select(order => order.Status).SingleAsync(Ct);
    }
}
