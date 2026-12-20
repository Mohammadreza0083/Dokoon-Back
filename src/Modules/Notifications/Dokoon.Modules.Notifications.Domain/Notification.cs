using Dokoon.SharedKernel;

namespace Dokoon.Modules.Notifications.Domain;

public sealed class Notification : AggregateRoot<Guid>
{
    public string Audience { get; private set; } = string.Empty;
    public Guid RecipientId { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public string? TargetScreen { get; private set; }
    public Guid? TargetId { get; private set; }
    public long? RefundAmountToman { get; private set; }
    public Guid SourceEventId { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private Notification()
    {
    }

    public static Notification Create(string audience, Guid recipientId, string kind, string title, string body,
        string? targetScreen, Guid? targetId, Guid sourceEventId, DateTimeOffset now)
    {
        var notification = new Notification
        {
            Id = Ids.New(),
            Audience = audience,
            RecipientId = recipientId,
            Kind = kind,
            Title = title,
            Body = body,
            TargetScreen = targetScreen,
            TargetId = targetId,
            SourceEventId = sourceEventId,
            CreatedAt = now,
        };
        notification.Raise(new NotificationCreated(Ids.New(), now, notification.Id));
        return notification;
    }

    public void RecordRefundAmount(long amount) => RefundAmountToman = amount;

    public void MarkRead(DateTimeOffset now) => ReadAt ??= now;
}
