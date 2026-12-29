using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Support.Application;
using Dokoon.Modules.Support.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Support.Endpoints;

/// <summary>Registers support services and routes.</summary>
public sealed class SupportModule : IModule
{
    /// <inheritdoc />
    public string Name => "Support";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddDbContext<SupportDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            SupportDbContext.SchemaName, typeof(SupportDbContext).Assembly));
        services.AddOutboxDispatcher<SupportDbContext>();
        services.AddScoped<TicketAttachments>();
        services.AddScoped<ISupportSettings, SupportSettingsStore>();
        services.AddScoped<Dokoon.Modules.Content.Contracts.IPublicSupportSettings, PublicSupportSettingsReader>();
        services.AddScoped<Dokoon.Modules.Content.Contracts.IRejectReasons, RejectReasonReader>();
        services.AddScoped<IAdminInbox, AdminInbox>();
        services.AddScoped<AdminRequesterNames>();
        services.AddScoped<ISupportStore, SupportStore>();
        services.AddKeyedScoped<IUnitOfWork>(Name, (sp, _) => new EfUnitOfWork<SupportDbContext>(sp.GetRequiredService<SupportDbContext>()));
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        SupportEndpoints.Map(v1);
        AdminInboxEndpoints.Map(v1);
    }
}
