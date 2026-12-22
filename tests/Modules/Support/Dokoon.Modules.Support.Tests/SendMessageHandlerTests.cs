using Dokoon.Modules.Support.Application;
using Dokoon.Modules.Support.Domain;
using Dokoon.SharedKernel;
using NSubstitute;

namespace Dokoon.Modules.Support.Tests;

public sealed class SendMessageHandlerTests
{
    [Fact]
    public async Task Missing_or_foreign_ticket_is_never_modified()
    {
        var store = Substitute.For<ISupportStore>();
        var request = new SendMessageCommand(new(Ids.New(), "CUSTOMER"), Ids.New(), "Hello");
        var result = await new SendMessageHandler(store, TimeProvider.System,
            new(Substitute.For<Dokoon.Modules.Media.Contracts.IUploadQuery>(), Substitute.For<ISupportSettings>())).Handle(request, TestContext.Current.CancellationToken);
        result.Error.ShouldBe(CommonErrors.NotFound);
        await store.DidNotReceiveWithAnyArgs().SaveAsync(null!, false, default);
    }

    [Fact]
    public async Task Followup_removes_internal_archive_and_returns_the_thread()
    {
        var store = Substitute.For<ISupportStore>();
        var owner = new Owner(Ids.New(), "COURIER");
        var ticket = new Ticket { OwnerId = owner.UserId, Role = owner.Role, ReasonCode = "other" };
        ticket.Reply();
        ticket.SetArchived(true);
        var ct = TestContext.Current.CancellationToken;
        store.FindAsync(owner, ticket.Id, ct).Returns(ticket);
        var result = await new SendMessageHandler(store, TimeProvider.System,
            new(Substitute.For<Dokoon.Modules.Media.Contracts.IUploadQuery>(), Substitute.For<ISupportSettings>())).Handle(new(owner, ticket.Id, "Follow up"), ct);
        result.Value.Status.ShouldBe("IN_REVIEW");
        result.Value.Messages.Single().Text.ShouldBe("Follow up");
        ticket.IsArchived.ShouldBeFalse();
        await store.Received(1).SaveAsync(ticket, false, ct);
    }
}
