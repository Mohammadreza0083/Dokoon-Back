using Dokoon.Modules.Support.Domain;

namespace Dokoon.Modules.Support.Tests;

public sealed class TicketTests
{
    [Fact]
    public void Requester_followup_reopens_an_answered_ticket()
    {
        var ticket = new Ticket();
        ticket.Status.ShouldBe(TicketStatus.Submitted);
        ticket.Reply();
        ticket.Status.ShouldBe(TicketStatus.Answered);
        ticket.SetArchived(true);
        ticket.IsArchived.ShouldBeTrue();
        ticket.Status.ShouldBe(TicketStatus.Answered);
        ticket.FollowUp();
        ticket.Status.ShouldBe(TicketStatus.InReview);
        ticket.IsArchived.ShouldBeFalse();
    }
}
