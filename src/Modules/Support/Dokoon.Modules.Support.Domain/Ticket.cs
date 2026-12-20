namespace Dokoon.Modules.Support.Domain;

public enum TicketStatus
{
    Submitted,
    InReview,
    Answered
}

public sealed class Ticket
{
    public TicketStatus Status { get; private set; } = TicketStatus.Submitted;
    public bool IsArchived { get; private set; }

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
