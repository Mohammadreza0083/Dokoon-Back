using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Onboarding.Application.Admin;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Application.Registration;

namespace Dokoon.Modules.Onboarding.Tests;

public sealed class AdminRegistrationTests
{
    [Fact]
    public async Task City_admin_cannot_list_another_city()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(Ids.New()));
        var store = Substitute.For<IAdminRestaurantApplications>();
        var handler = new RegistrationAdminHandler(scopes, store, Substitute.For<IPartnerDocuments>(),
            Substitute.For<IPartnerDocTypes>(), Substitute.For<IUploadQuery>(), Substitute.For<IUserDirectory>(),
            Substitute.For<IPublicCityNames>(), Substitute.For<IAdminAuditLog>(), TimeProvider.System,
            Substitute.For<IRestaurantTermsAcceptance>());

        var result = await handler.Handle(new ListRegistrationsQuery(actor, Ids.New(), "RESTAURANT", "PENDING", null, 1, 20), ct);

        result.Error.ShouldBe(CommonErrors.Forbidden);
        store.ReceivedCalls().ShouldBeEmpty();
    }
}
