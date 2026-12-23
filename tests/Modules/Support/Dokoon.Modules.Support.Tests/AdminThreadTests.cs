using Dokoon.Modules.Support.Application;
using Dokoon.Modules.Support.Domain;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Support.Tests;

public sealed class AdminThreadTests
{
    [Fact]
    public void Opening_is_idempotent_and_internal_notes_stay_private()
    {
        var ticket = new Ticket();
        ticket.Open();
        ticket.Status.ShouldBe(TicketStatus.InReview);
        ticket.AddAdminMessage("Internal", true, DateTimeOffset.UnixEpoch);
        ticket.AddAdminMessage("Public", false, DateTimeOffset.UnixEpoch);
        ticket.Open();
        ticket.Status.ShouldBe(TicketStatus.Answered);
        ticket.Messages.Count.ShouldBe(2);
        ticket.PublicMessages.Single().Text.ShouldBe("Public");
    }
}
