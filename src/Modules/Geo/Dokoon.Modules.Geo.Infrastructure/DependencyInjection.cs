using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Geo.Application.Abstractions;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Geo.Infrastructure.Maps;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Geo.Infrastructure;

public static class DependencyInjection
{
    public const string ModuleKey = "Geo";

    /// <summary>DbContext, unit of work (keyed "Geo"), <c>GeoReadStore</c> as both read store and IServiceAreaQuery.</summary>
    public static IServiceCollection AddGeoInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        // Resolved lazily: the host reads configuration only after Build(), so test overrides apply.
        services.AddDbContext<GeoDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            GeoDbContext.SchemaName,
            typeof(GeoDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(ModuleKey, (sp, _) => new EfUnitOfWork<GeoDbContext>(sp.GetRequiredService<GeoDbContext>()));

        services.AddScoped<GeoReadStore>();
        services.AddScoped<IGeoReadStore>(sp => sp.GetRequiredService<GeoReadStore>());
        services.AddScoped<IServiceAreaQuery>(sp => sp.GetRequiredService<GeoReadStore>());
        services.AddScoped<ICityDirectory>(sp => sp.GetRequiredService<GeoReadStore>());

        // E3 T7: map providers. Keys travel in headers; the clients keep the default HTTP logging off anyway.
        services.AddOptions<MapOptions>().Configure(o => configuration.GetSection(MapOptions.Section).Bind(o));
        services.AddTransient(sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<MapOptions>>().Value);
        services.AddTransient(sp => sp.GetRequiredService<MapOptions>().Neshan);
        services.AddTransient(sp => sp.GetRequiredService<MapOptions>().Balad);
        services.AddHttpClient<NeshanClient>(c => c.Timeout = TimeSpan.FromSeconds(5)).RemoveAllLoggers();
        services.AddHttpClient<BaladClient>(c => c.Timeout = TimeSpan.FromSeconds(5)).RemoveAllLoggers();
        services.AddTransient<IRouteMatrix>(sp => sp.GetRequiredService<NeshanClient>());
        services.AddTransient<IReverseGeocoder, FallbackReverseGeocoder>();
        // E3 T7: the implementation adds MapOptionsValidator with ValidateOnStart.
        return services;
    }
}
