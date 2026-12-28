using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Promotions.Application;
using Dokoon.Modules.Promotions.Application.Admin;
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.Modules.Promotions.Infrastructure;
using Dokoon.Modules.Promotions.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Promotions.Endpoints;

/// <summary>Composition entry point of the Promotions module.</summary>
public sealed class PromotionsModule : IModule
{
    /// <inheritdoc />
    public string Name => "Promotions";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddDbContext<PromotionsDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            PromotionsDbContext.SchemaName,
            typeof(PromotionsDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(Name, (sp, _) => new EfUnitOfWork<PromotionsDbContext>(sp.GetRequiredService<PromotionsDbContext>()));
        services.AddOutboxDispatcher<PromotionsDbContext>();
        services.AddScoped<InboxGuard<PromotionsDbContext>>();
        services.AddOptions<PromotionsOptions>().BindConfiguration(Name).ValidateOnStart();
        services.AddSingleton<IValidateOptions<PromotionsOptions>, PromotionsOptionsValidator>();
        services.AddSingleton<FailedLookupCounter>();
        services.AddScoped<IPromoEvaluator, PromoEvaluator>();
        services.AddScoped<IPromoReservations, PromoReservations>();
        services.AddSingleton<IPromoQuoteState, PromoQuoteState>();
        services.AddScoped<IPromotionReads, PromotionReads>();
        services.AddScoped<IAdminDiscountCodes, AdminDiscountCodes>();
        services.AddScoped<IAdminBannerStore, AdminBannerStore>();
        services.AddScoped<ICampaignBanners, CampaignBanners>();
        services.AddScoped<IRestaurantHighlights, RestaurantHighlights>();
        services.AddScoped<IIntegrationEventConsumer<OrderCanceled>, ReservationReleaseConsumers>();
        services.AddScoped<IIntegrationEventConsumer<OrderExpired>, ReservationReleaseConsumers>();
        services.AddScoped<IIntegrationEventConsumer<OrderStatusChanged>, ReservationReleaseConsumers>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ReservationSweeper>();
        services.AddHostedService<ReservationSweepWorker>();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        PromoEndpoints.Map(v1);
        AdminDiscountEndpoints.Map(v1);
        AdminBannerEndpoints.Map(v1);
        CampaignEndpoints.Map(v1);
    }
}
