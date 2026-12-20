using Dokoon.Modules.Notifications.Infrastructure;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Api.IntegrationTests.Notifications;

public sealed class NotificationRetentionTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task A_sweep_removes_messages_older_than_the_retention_period()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow().AddDays(2));
        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        var recipient = Ids.New();
        var expired = CustomerNotificationEndpointTests.Add(db, "customer", recipient, clock.GetUtcNow().AddDays(-91));
        var recent = CustomerNotificationEndpointTests.Add(db, "customer", recipient, clock.GetUtcNow().AddDays(-89));
        await db.SaveChangesAsync(ct);

        using var job = new NotificationRetentionJob(fx.Api.Services.GetRequiredService<IServiceScopeFactory>(), clock,
            new OptionsWrapper<NotificationsOptions>(new NotificationsOptions()), NullLogger<NotificationRetentionJob>.Instance);
        await job.RunOnceAsync(ct);

        (await db.Notifications.Where(x => x.RecipientId == recipient).Select(x => x.Id).ToArrayAsync(ct)).ShouldBe([recent.Id]);
        (await db.Notifications.AnyAsync(x => x.Id == expired.Id, ct)).ShouldBeFalse();
    }
}
