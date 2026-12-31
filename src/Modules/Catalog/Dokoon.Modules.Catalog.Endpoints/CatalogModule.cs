using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Catalog.Application.Admin;
using Dokoon.Modules.Catalog.Application.Discovery;
using Dokoon.Modules.Catalog.Application.Panel;
using Dokoon.Modules.Catalog.Application.Photos;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Catalog.Infrastructure;
using Dokoon.Modules.Catalog.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Catalog.Endpoints;

/// <summary>Composition entry point of the Catalog module.</summary>
public sealed class CatalogModule : IModule
{
    /// <inheritdoc />
    public string Name => "Catalog";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddDbContext<CatalogDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            CatalogDbContext.SchemaName,
            typeof(CatalogDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(Name, (sp, _) => new EfUnitOfWork<CatalogDbContext>(sp.GetRequiredService<CatalogDbContext>()));
        services.AddOptions<CatalogOptions>().BindConfiguration("Catalog")
            .Validate(options => double.IsFinite(options.MaxDeliveryKm) && options.MaxDeliveryKm > 0,
                "Catalog:MaxDeliveryKm must be a positive distance.")
            .ValidateOnStart();
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<CatalogOptions>>().Value);
        services.AddScoped<ICatalogReads, CatalogReadStore>();
        services.AddScoped<IRestaurantFinanceScope, RestaurantFinanceScope>();
        services.AddScoped<IAdminRestaurants, AdminRestaurants>();
        services.AddScoped<IRestaurantDeliveryHistory, RestaurantDeliveryHistory>();
        services.AddScoped<IAdminDishPhotos, AdminDishPhotos>();
        services.AddScoped<CatalogLocationResolver>();
        services.AddSingleton<IDeliveryFeePolicy, FixedDeliveryFeePolicy>();
        services.AddScoped<IFoodDiscounts, FoodDiscounts>();
        services.AddScoped<CatalogPresentation>();
        services.AddScoped<CatalogCardsProvider>();
        services.AddScoped<IRestaurantCards>(sp => sp.GetRequiredService<CatalogCardsProvider>());
        services.AddScoped<IRestaurantCatalog>(sp => sp.GetRequiredService<CatalogCardsProvider>());
        services.AddScoped<IBannerTargetCatalog, BannerTargetCatalog>();
        services.AddScoped<ICatalogExplore, CatalogExploreStore>();
        services.AddScoped<IIntegrationEventConsumer<SubjectSuspended>, DeleteCatalogSearchHistory>();
        services.AddScoped<IIntegrationEventConsumer<OrderRated>, ApplyOrderRating>();
        services.AddScoped<IIntegrationEventConsumer<Dokoon.Modules.Reviews.Contracts.FoodRatingChanged>, ApplyFoodRating>();
        services.AddScoped<Dokoon.BuildingBlocks.Infrastructure.Inbox.InboxGuard<CatalogDbContext>>();
        services.AddOutboxDispatcher<CatalogDbContext>();
        services.AddScoped<IIntegrationEventConsumer<OwnCourierAvailabilityChanged>, OwnCourierAvailabilityPublisher>();
        services.AddScoped<IHomeBanners, HomeBanners>();
        services.AddOptions<HomeOptions>().BindConfiguration("Catalog:Home");
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<HomeOptions>>().Value);
        services.AddScoped<ManagedRestaurants>();
        services.AddScoped<IManagedRestaurants>(sp => sp.GetRequiredService<ManagedRestaurants>());
        services.AddScoped<Dokoon.Modules.Catalog.Contracts.IManagedRestaurantDirectory>(sp => sp.GetRequiredService<ManagedRestaurants>());
        services.AddScoped<Dokoon.BuildingBlocks.Application.Events.IIntegrationEventConsumer<Dokoon.Modules.Onboarding.Contracts.RestaurantApplicationSubmitted>, Dokoon.Modules.Catalog.Infrastructure.Persistence.RestaurantApplicationSubmittedConsumer>();
        services.AddScoped<Dokoon.BuildingBlocks.Application.Events.IIntegrationEventConsumer<Dokoon.Modules.Onboarding.Contracts.RestaurantApplicationApproved>, Dokoon.Modules.Catalog.Infrastructure.Persistence.RestaurantApplicationApprovedConsumer>();
        services.AddScoped<IManagedMenu, ManagedMenuStore>();
        services.AddScoped<IPhotoOwners, PhotoOwners>();
        services.AddHostedService<ExpiredDiscountSweeper>();
        services.AddScoped<IAuthorizationHandler, ManagedRestaurantAuthorization>();
        services.AddAuthorizationBuilder().AddPolicy(ManagedRestaurantRequirement.Policy,
            policy => policy.RequireAuthenticatedUser().AddRequirements(new ManagedRestaurantRequirement()));
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        DiscoveryEndpoints.Map(v1);
        AdminRestaurantEndpoints.Map(v1);
        AdminDishPhotoEndpoints.Map(v1);
        ExploreEndpoints.Map(v1);
        PanelEndpoints.Map(v1);
        MenuEndpoints.Map(v1);
    }
}
