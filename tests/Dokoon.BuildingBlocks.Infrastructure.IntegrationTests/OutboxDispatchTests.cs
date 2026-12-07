using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetTopologySuite.Geometries;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

/// <summary>E3 T1: integration events leave the outbox and reach their in-process handlers.</summary>
[Collection(nameof(PostgresCollection))]
public sealed class OutboxDispatchTests(PostgresFixture db) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public sealed class Recorder
    {
        public List<Guid> Seen { get; } = [];
        public int FailuresLeft { get; set; }
    }

    private sealed class RecordingHandler(Recorder recorder) : IIntegrationEventConsumer<TestOrderPlaced>
    {
        public Task HandleAsync(TestOrderPlaced integrationEvent, CancellationToken ct)
        {
            lock (recorder)
            {
                if (recorder.FailuresLeft > 0)
                {
                    recorder.FailuresLeft--;
                    throw new InvalidOperationException("transient");
                }

                recorder.Seen.Add(integrationEvent.OrderId);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class SecondHandler(Recorder recorder) : IIntegrationEventConsumer<TestOrderPlaced>
    {
        public Task HandleAsync(TestOrderPlaced integrationEvent, CancellationToken ct)
        {
            lock (recorder) recorder.Seen.Add(Guid.Empty);
            return Task.CompletedTask;
        }
    }

    public async ValueTask InitializeAsync()
    {
        await TestSchema.EnsureAsync(db.Owner, Ct);
        await using var owner = TestDbContext.Create(db.Owner);
        await owner.Database.ExecuteSqlRawAsync("DELETE FROM testmod.outbox_messages;", Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private ServiceProvider Services(Recorder recorder, bool twoHandlers = false)
    {
        var services = new ServiceCollection();
        services.AddSingleton(recorder);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped(_ => TestDbContext.Create(db.App));
        services.AddScoped<IIntegrationEventConsumer<TestOrderPlaced>, RecordingHandler>();
        if (twoHandlers) services.AddScoped<IIntegrationEventConsumer<TestOrderPlaced>, SecondHandler>();
        services.AddOutboxDispatcher<TestDbContext>(o => o.Interval = TimeSpan.FromMilliseconds(50));
        return services.BuildServiceProvider();
    }

    private async Task<Guid> PlaceOrderAsync()
    {
        await using var ctx = TestDbContext.Create(db.App);
        var order = new TestOrder(Ids.New(), "dispatch", DateTimeOffset.UtcNow, new Point(51.4, 35.7) { SRID = 4326 });
        order.Place();
        ctx.Orders.Add(order);
        await ctx.SaveChangesAsync(Ct);
        return order.Id;
    }

    private static OutboxDispatcher<TestDbContext> Dispatcher(ServiceProvider sp)
        => sp.GetServices<IHostedService>().OfType<OutboxDispatcher<TestDbContext>>().Single();

    [Fact]
    public async Task Registration_adds_one_background_dispatcher_per_context()
    {
        await using var sp = Services(new Recorder());

        sp.GetServices<IHostedService>().OfType<OutboxDispatcher<TestDbContext>>().Count().ShouldBe(1);
        sp.GetRequiredService<IOutboxPublisher>().ShouldBeOfType<InProcessOutboxPublisher>();
    }

    [Fact]
    public async Task A_dispatch_pass_delivers_the_event_to_every_handler_and_marks_it_processed()
    {
        var recorder = new Recorder();
        await using var sp = Services(recorder, twoHandlers: true);
        var orderId = await PlaceOrderAsync();

        (await Dispatcher(sp).DispatchOnceAsync(Ct)).ShouldBe(1);

        recorder.Seen.ShouldBe([orderId, Guid.Empty], ignoreOrder: true);
        await using var ctx = TestDbContext.Create(db.App);
        (await ctx.Set<OutboxMessage>().SingleAsync(Ct)).ProcessedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_failing_handler_leaves_the_message_for_a_later_pass()
    {
        var recorder = new Recorder { FailuresLeft = 1 };
        await using var sp = Services(recorder);
        var orderId = await PlaceOrderAsync();

        (await Dispatcher(sp).DispatchOnceAsync(Ct)).ShouldBe(0);
        (await Dispatcher(sp).DispatchOnceAsync(Ct)).ShouldBe(1);

        recorder.Seen.ShouldBe([orderId]);
    }

    [Fact]
    public async Task An_event_without_handlers_is_simply_marked_processed()
    {
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped(_ => TestDbContext.Create(db.App));
        services.AddOutboxDispatcher<TestDbContext>();
        await using var sp = services.BuildServiceProvider();
        await PlaceOrderAsync();

        (await Dispatcher(sp).DispatchOnceAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task The_background_service_drains_the_outbox_on_its_own()
    {
        var recorder = new Recorder();
        await using var sp = Services(recorder);
        var orderId = await PlaceOrderAsync();

        var hosted = Dispatcher(sp);
        await hosted.StartAsync(Ct);
        for (var i = 0; i < 100 && recorder.Seen.Count == 0; i++) await Task.Delay(50, Ct);
        await hosted.StopAsync(Ct);

        recorder.Seen.ShouldBe([orderId]);
    }
}
