using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Reviews.Application.Abstractions;
using Dokoon.Modules.Reviews.Infrastructure;
using Dokoon.Modules.Reviews.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Reviews.Endpoints;

/// <summary>Composition entry point of the Reviews module.</summary>
public sealed class ReviewsModule : IModule
{
    /// <inheritdoc />
    public string Name => "Reviews";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddDbContext<ReviewsDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            ReviewsDbContext.SchemaName,
            typeof(ReviewsDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(Name, (sp, _) => new EfUnitOfWork<ReviewsDbContext>(sp.GetRequiredService<ReviewsDbContext>()));
        services.AddOutboxDispatcher<ReviewsDbContext>();
        services.AddScoped<InboxGuard<ReviewsDbContext>>();
        services.AddOptions<ReviewsOptions>().BindConfiguration(Name).ValidateOnStart();
        services.AddSingleton<IValidateOptions<ReviewsOptions>, ReviewsOptionsValidator>();
        services.AddScoped<IReviewSettings, ReviewSettings>();
        services.AddScoped<Dokoon.Modules.Reviews.Application.IAdminReviews, AdminReviews>();
        services.AddScoped<IFoodLookup, FoodLookup>();
        services.AddScoped<IReviewEligibility, DeliveredOrderEligibility>();
        services.AddScoped<IBannedTerms, BannedTermsCache>();
        services.AddScoped<ReviewStore>();
        services.AddScoped<IReviewStore>(sp => sp.GetRequiredService<ReviewStore>());
        services.AddScoped<IReviewModerationStore>(sp => sp.GetRequiredService<ReviewStore>());
        services.AddMemoryCache();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        FoodReviewEndpoints.Map(v1);
        AdminReviewEndpoints.Map(v1);
    }
}
