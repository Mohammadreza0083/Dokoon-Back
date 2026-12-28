using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Application.Admin;

namespace Dokoon.Modules.Onboarding.Tests.Domain;

public sealed class CommissionAuthorizationTests
{
    [Fact]
    public async Task City_admin_cannot_change_a_fleet_commission()
    {
        var actor = Ids.New();
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, Arg.Any<CancellationToken>()).Returns(new AdminCityScope(Ids.New()));
        var store = Substitute.For<IAdminCourierReviewStore>();
        var confirm = Substitute.For<IAdminRiskConfirmation>();
        var audit = Substitute.For<IAdminAuditLog>();
        var handler = new UpdateFleetCommissionHandler(scopes, store, confirm, audit);
        var result = await handler.Handle(new UpdateFleetCommission(actor, Ids.New(),
            new FleetCommissionInput(5, "test commission change", null)), CancellationToken.None);
        result.Error.ShouldBe(CommonErrors.Forbidden);
        await confirm.DidNotReceiveWithAnyArgs().VerifyAsync(default, default!, default);
    }
}
