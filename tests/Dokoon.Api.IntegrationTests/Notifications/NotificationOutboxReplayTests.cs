using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.Modules.Notifications.Infrastructure;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.Modules.Notifications.Infrastructure.Push;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Dokoon.Api.IntegrationTests.Notifications.NotificationDispatchTests;

namespace Dokoon.Api.IntegrationTests.Notifications;

public sealed class NotificationOutboxReplayTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Outbox_replays_only_the_failed_target_after_recording_the_first_success()
    {
        await using (var migrations = NotificationsDbContext.Create(postgres.Owner))
        {
            await migrations.Database.MigrateAsync(Ct);
        }

        var clock = TimeProvider.System;
        var customer = Ids.New();
        var notification = Notification.Create(NotificationAudience.Customer, customer, NotificationKinds.OrderRejected,
            "Test title", "Test body", null, null, Ids.New(), clock.GetUtcNow());
        await using (var seed = NotificationsDbContext.Create(postgres.App))
        {
            seed.Notifications.Add(notification);
            await seed.SaveChangesAsync(Ct);
        }

        const string firstToken = "synthetic-first-outbox-device";
        const string secondToken = "synthetic-second-outbox-device";
        var devices = Substitute.For<IPushDeviceDirectory>();
        devices.ForUserAsync(customer, Arg.Any<CancellationToken>()).Returns(
            Task.FromResult<IReadOnlyList<PushTarget>>([new("fcm", "first", firstToken), new("fcm", "second", secondToken)]));
        var preferences = Substitute.For<ICustomerNotificationPreferences>();
        preferences.OrdersEnabledAsync(customer, Arg.Any<CancellationToken>()).Returns(true);
        var sms = Substitute.For<ISmsNotifier>();
        var recipient = new SmsTarget("sms-recipient", "synthetic-phone", "synthetic-template", []);
        sms.ResolveAsync(Arg.Any<Notification>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<SmsTarget?>(recipient));
        sms.SendAsync(recipient, Arg.Any<CancellationToken>()).Returns(PushOutcome.Sent);
        var failedOnce = false;
        var sender = new RecordingPush("fcm", token =>
        {
            if (token == secondToken && !failedOnce)
            {
                failedOnce = true;
                return PushOutcome.TransientFailure;
            }

            return PushOutcome.Sent;
        });

        var catalog = Substitute.For<IRestaurantCatalog>();
        var realtime = new RestaurantRealtimeNotifier(Substitute.For<IRealtimeBus>());
        var protector = new NotificationTargetProtector(new EphemeralDataProtectionProvider(), new ConfigurationManager());
        await using var services = new ServiceCollection()
            .AddScoped(_ => NotificationsDbContext.Create(postgres.App))
            .AddScoped<IIntegrationEventConsumer<NotificationCreated>>(sp =>
            {
                var db = sp.GetRequiredService<NotificationsDbContext>();
                return new NotificationDispatcher(db, new PushTargetsResolver(devices, db, protector, catalog), preferences,
                    realtime, sms, [sender], NullLogger<NotificationDispatcher>.Instance);
            })
            .BuildServiceProvider();
        var publisher = new InProcessOutboxPublisher(services.GetRequiredService<IServiceScopeFactory>());

        await using (var firstPass = NotificationsDbContext.Create(postgres.App))
        {
            (await new OutboxProcessor<NotificationsDbContext>(firstPass, publisher, clock).ProcessBatchAsync(1, Ct)).ShouldBe(0);
        }

        await using var verify = NotificationsDbContext.Create(postgres.App);
        var pending = await verify.Set<OutboxMessage>().AsNoTracking().SingleAsync(Ct);
        pending.Attempts.ShouldBe(1);
        pending.ProcessedAt.ShouldBeNull();
        var failedPass = await verify.Deliveries.AsNoTracking().ToDictionaryAsync(row => row.TargetHash, Ct);
        failedPass["first"].Status.ShouldBe(Delivery.Sent);
        failedPass["second"].Status.ShouldBe(Delivery.Failed);
        failedPass["sms-recipient"].Status.ShouldBe(Delivery.Sent);
        sender.Tokens.ShouldBe([firstToken, secondToken]);

        await using (var retry = NotificationsDbContext.Create(postgres.App))
        {
            var processor = new OutboxProcessor<NotificationsDbContext>(retry, publisher, clock);
            (await processor.ProcessBatchAsync(1, Ct)).ShouldBe(1);
            (await processor.ProcessBatchAsync(1, Ct)).ShouldBe(0);
        }

        var processed = await verify.Set<OutboxMessage>().AsNoTracking().SingleAsync(Ct);
        processed.Id.ShouldBe(pending.Id);
        processed.Attempts.ShouldBe(1);
        processed.ProcessedAt.ShouldNotBeNull();
        processed.Error.ShouldBeNull();
        (await verify.Deliveries.AsNoTracking().ToListAsync(Ct)).ShouldAllBe(row => row.Status == Delivery.Sent);
        sender.Tokens.ShouldBe([firstToken, secondToken, secondToken]);
        await sms.Received(1).SendAsync(recipient, Arg.Any<CancellationToken>());
    }
}
