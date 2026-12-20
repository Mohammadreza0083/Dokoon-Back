using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Notifications.Domain;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Notifications.Tests;

public sealed class NotificationTests
{
    [Fact]
    public void Creation_raises_an_event_and_repeated_reads_preserve_the_first_timestamp()
    {
        var now = DateTimeOffset.UnixEpoch;
        var source = Ids.New();
        var recipient = Ids.New();
        var notification = Notification.Create("customer", recipient, NotificationKinds.OrderAccepted,
            "Title", "Body", "order", Ids.New(), source, now);

        notification.Id.ShouldNotBe(Guid.Empty);
        notification.SourceEventId.ShouldBe(source);
        notification.RecipientId.ShouldBe(recipient);
        notification.ReadAt.ShouldBeNull();
        notification.DomainEvents.OfType<NotificationCreated>().ShouldHaveSingleItem().NotificationId.ShouldBe(notification.Id);

        notification.MarkRead(now.AddMinutes(1));
        notification.MarkRead(now.AddMinutes(2));
        notification.ReadAt.ShouldBe(now.AddMinutes(1));
    }
}
