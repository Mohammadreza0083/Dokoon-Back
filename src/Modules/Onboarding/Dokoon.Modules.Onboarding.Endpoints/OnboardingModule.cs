using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Infrastructure.Partners;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Onboarding.Endpoints;

/// <summary>Composition entry point of the Onboarding module.</summary>
public sealed class OnboardingModule : IModule
{
    /// <inheritdoc />
    public string Name => "Onboarding";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddDbContext<OnboardingDbContext>((_, options) => options.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            OnboardingDbContext.SchemaName,
            typeof(OnboardingDbContext).Assembly));
        services.AddScoped<IPartnerStatusQuery, PartnerStatusQuery>();
        services.AddOutboxDispatcher<OnboardingDbContext>();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
    }
}
