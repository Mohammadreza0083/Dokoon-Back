using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Application.Admin;
using Dokoon.Modules.Catalog.Application.Discovery;
using Dokoon.Modules.Catalog.Application.Panel;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Catalog.Tests.Application;

public sealed class OwnCourierLimitHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(20_001, 5)]
    [InlineData(20_000, 5.1)]
    public async Task Admin_cannot_save_own_courier_values_above_platform_limits(long fee, double radius)
    {
        var restaurant = CreateRestaurant();
        var actor = Ids.New();
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, Arg.Any<CancellationToken>()).Returns(new AdminCityScope(null));
        var confirmation = Substitute.For<IAdminRiskConfirmation>();
        confirmation.VerifyAsync(actor, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        var restaurants = Substitute.For<IAdminRestaurants>();
        restaurants.FindAsync(restaurant.Id, null, true, Arg.Any<CancellationToken>()).Returns(restaurant);
        var history = Substitute.For<IRestaurantDeliveryHistory>();
        var actors = Substitute.For<IAdminActorNames>();
        actors.DisplayNameAsync(actor, Arg.Any<CancellationToken>()).Returns("Admin");
        // Create through DI so the current constructor remains compilable before the fix.
        using var services = new ServiceCollection()
            .AddSingleton(scopes).AddSingleton(confirmation).AddSingleton(restaurants).AddSingleton(history)
            .AddSingleton(actors).AddSingleton<TimeProvider>(new FakeTimeProvider(Now)).AddSingleton(Finance()).BuildServiceProvider();
        var handler = ActivatorUtilities.CreateInstance<AdminRestaurantDeliveryHandler>(services);
        var input = new AdminRestaurantDeliveryInput("RESTAURANT", fee, radius, "Update details", "fixture-password");

        var result = await handler.Handle(new SetAdminRestaurantDelivery(actor, restaurant.Id, input, null), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Kind.ShouldBe(ErrorKind.Validation);
        restaurant.DefaultCourier.ShouldBe("loghmechi");
        history.DidNotReceive().Add(Arg.Any<Guid>(), Arg.Any<RestaurantDeliveryChange>());
    }

    [Fact]
    public async Task Panel_can_save_unrelated_settings_when_existing_own_courier_values_exceed_new_limits()
    {
        var restaurant = CreateRestaurant();
        restaurant.UpdateSettings(true, true, 30, 45, "own", ownCourierFee: 25_000, ownCourierRadiusKm: 6).IsSuccess.ShouldBeTrue();
        var handler = Panel(restaurant);

        var result = await handler.Handle(new SetRestaurantSettingsCommand(restaurant.ManagerUserId,
            new RestaurantSettingsInput(false, true, 30, 45)), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        restaurant.OwnCourierFee.ShouldBe(25_000L);
        restaurant.AllowCash.ShouldBeFalse();
    }

    [Theory]
    [InlineData(20_001L, null)]
    [InlineData(null, 5.1)]
    public async Task Panel_rejects_new_values_over_limit(long? fee, double? radius)
    {
        var restaurant = CreateRestaurant();
        restaurant.UpdateSettings(true, true, 30, 45, "own", ownCourierFee: 10_000, ownCourierRadiusKm: 4).IsSuccess.ShouldBeTrue();
        var handler = Panel(restaurant);

        var result = await handler.Handle(new SetRestaurantSettingsCommand(restaurant.ManagerUserId,
            new RestaurantSettingsInput(true, true, 30, 45, OwnCourierFee: fee, OwnCourierRadiusKm: radius)), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Kind.ShouldBe(ErrorKind.Validation);
    }

    private static Restaurant CreateRestaurant() => Restaurant.Create(Ids.New(),
        new RestaurantDetails("Kitchen", null, "Test street", GeoPoint.Create(35.7, 51.4).Value, null), Ids.New(), 10_000, Now).Value;

    private static IGlobalFinancePolicy Finance()
    {
        var finance = Substitute.For<IGlobalFinancePolicy>();
        finance.ReadAsync(Arg.Any<CancellationToken>()).Returns(new GlobalFinancePolicy(12, null, 80, new OwnCourierLimits(20_000, 5), []));
        return finance;
    }

    private static PanelHandlers Panel(Restaurant restaurant)
    {
        var restaurants = Substitute.For<IManagedRestaurants>();
        restaurants.FindAsync(restaurant.ManagerUserId, Arg.Any<CancellationToken>()).Returns(restaurant);
        return new PanelHandlers(restaurants, Substitute.For<IUserDirectory>(), new CatalogLocationResolver(Substitute.For<IServiceAreaQuery>()),
            Substitute.For<IOrderPolicyInfo>(), Substitute.For<IRestaurantPayoutInfo>(), Substitute.For<IRestaurantTermsConfirmation>(),
            new FakeTimeProvider(Now), Substitute.For<IRestaurantDeliveryHistory>(), Finance());
    }
}
