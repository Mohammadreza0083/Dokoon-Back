using Dokoon.SharedKernel;

namespace Dokoon.Modules.Support.Domain;

public enum TicketStatus
{
    Submitted,
    InReview,
    Answered
}

public sealed class Ticket
{
    /// <summary>A customer asks to cancel an order. Food can be ready within minutes, so these lead the queue.</summary>
    public const string CancelRequest = "cancel_request";

    public Guid Id { get; init; } = Ids.New();
    public Guid OwnerId { get; init; }
    public string Role { get; init; } = string.Empty;
    public string ReasonCode { get; init; } = string.Empty;
    public bool ActiveOrder { get; init; }
    public Guid? OrderId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public List<TicketMessage> Messages { get; } = [];
    public TicketStatus Status { get; private set; } = TicketStatus.Submitted;
    public bool IsArchived { get; private set; }

    public Guid? CityId { get; init; }
    public string? OrderNumber { get; init; }
    public IEnumerable<TicketMessage> PublicMessages => Messages.Where(x => x.Author != "note");

    public void Open()
    {
        if (Status == TicketStatus.Submitted) Status = TicketStatus.InReview;
    }

    public void AddAdminMessage(string text, bool note, DateTimeOffset now)
    {
        Messages.Add(new(Ids.New(), Id, note ? "note" : "support", text, now));
        if (!note) Reply();
    }

    public void SetArchived(bool archived) => IsArchived = archived;

    public void Reply()
    {
        Status = TicketStatus.Answered;
        IsArchived = false;
    }

    public void FollowUp()
    {
        if (Status == TicketStatus.Answered)
        {
            Status = TicketStatus.InReview;
        }

        IsArchived = false;
    }
}
