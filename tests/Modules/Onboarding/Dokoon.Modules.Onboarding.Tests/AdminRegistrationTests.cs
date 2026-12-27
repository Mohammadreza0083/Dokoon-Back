using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Application.Admin;
using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Tests;

public sealed class AdminRegistrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task List_uses_the_assigned_city_for_city_admins_and_the_filter_for_super_admins(bool super)
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var assignedCity = Ids.New();
        var requestedCity = Ids.New();
        var expectedCity = super ? requestedCity : assignedCity;
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(super ? null : assignedCity));
        var store = Substitute.For<IAdminRestaurantApplications>();
        store.ListAsync(expectedCity, RestaurantApplicationStatus.Pending, null, 0, 20, ct)
            .Returns((0, Array.Empty<RestaurantApplication>()));
        var handler = CreateHandler(scopes, store);

        var result = await handler.Handle(new ListRegistrationsQuery(actor, requestedCity, "RESTAURANT", "PENDING", null, 1, 20), ct);

        result.IsSuccess.ShouldBeTrue();
        await store.Received(1).ListAsync(expectedCity, RestaurantApplicationStatus.Pending, null, 0, 20, ct);
        if (!super)
        {
            await store.DidNotReceive().ListAsync(requestedCity, RestaurantApplicationStatus.Pending, null, 0, 20, ct);
        }
    }

    [Fact]
    public async Task Actor_without_a_trusted_city_scope_cannot_list_registrations()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var scopes = Substitute.For<IAdminCityScope>();
        var store = Substitute.For<IAdminRestaurantApplications>();
        var handler = CreateHandler(scopes, store);

        var result = await handler.Handle(new ListRegistrationsQuery(actor, Ids.New(), "RESTAURANT", "PENDING", null, 1, 20), ct);

        result.Error.ShouldBe(CommonErrors.Forbidden);
        store.ReceivedCalls().ShouldBeEmpty();
    }

    private static RegistrationAdminHandler CreateHandler(IAdminCityScope scopes, IAdminRestaurantApplications store)
        => new(scopes, store, Substitute.For<IPartnerDocuments>(), Substitute.For<IPartnerDocTypes>(), Substitute.For<IUploadQuery>(),
            Substitute.For<IUserDirectory>(), Substitute.For<IPublicCityNames>(), Substitute.For<IAdminAuditLog>(), TimeProvider.System);
}
