using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Support.Application;
using Dokoon.Modules.Support.Domain;
using Dokoon.SharedKernel;
using NSubstitute;

namespace Dokoon.Modules.Support.Tests;

public sealed class AdminThreadTests
{
    [Fact]
    public async Task Inbox_uses_the_assigned_city_and_normalizes_ticket_lookup_digits()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var assignedCity = Ids.New();
        var scope = Substitute.For<IAdminCityScope>();
        scope.GetAsync(actor, ct).Returns(new AdminCityScope(assignedCity));
        var inbox = Substitute.For<IAdminInbox>();
        var request = new InboxQuery(actor, Ids.New(), null, null, null, " \u06F1\u0662 ", false, 1, 20);
        var settings = Substitute.For<ISupportSettings>();
        settings.ReadAsync(ct).Returns(SupportOptions.Defaults());
        var requesterNames = new AdminRequesterNames(Substitute.For<ICustomerNames>(), Substitute.For<IRestaurantCatalog>(),
            Substitute.For<ICourierDirectory>());
        inbox.ListAsync(Arg.Any<InboxQuery>(), assignedCity, ct).Returns((0, []));

        var result = await new InboxHandler(scope, inbox, settings, requesterNames).Handle(request, ct);

        result.IsSuccess.ShouldBeTrue();
        await inbox.Received(1).ListAsync(Arg.Is<InboxQuery>(query => query.Q == "12"), assignedCity, ct);
    }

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
