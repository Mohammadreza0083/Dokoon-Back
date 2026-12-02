using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Content.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Content.Infrastructure;

/// <summary>Section "Content:AppConfig": what /app/config answers before the admin saves a configuration.</summary>
public sealed class AppConfigDefaultsOptions
{
    public const string Section = "Content:AppConfig";

    public string MinVersion { get; set; } = "1.0.0";
    public bool Maintenance { get; set; }
    public List<string> Maps { get; set; } = ["neshan", "balad"];
    public string DefaultMap { get; set; } = "neshan";
    public Dictionary<string, bool> Features { get; set; } = [];
}

internal sealed class AppConfigDefaults(IOptions<AppConfigDefaultsOptions> options) : IAppConfigDefaults
{
    public AppConfigView Defaults { get; } = Build(options.Value);

    // The same rules as a saved configuration: AppConfig.Create throws for bad settings at first use.
    private static AppConfigView Build(AppConfigDefaultsOptions o)
    {
        var maps = o.Maps.Distinct(StringComparer.Ordinal).ToList();
        var config = AppConfig.Create(o.MinVersion, o.Maintenance, maps, o.DefaultMap, o.Features);
        return new AppConfigView(config.MinVersion, config.Maintenance, config.Maps, config.DefaultMap, config.Features);
    }
}

public static class DependencyInjection
{
    public const string ModuleKey = "Content";

    public static IServiceCollection AddContentInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddDbContext<ContentDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            ContentDbContext.SchemaName,
            typeof(ContentDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(ModuleKey, (sp, _) => new EfUnitOfWork<ContentDbContext>(sp.GetRequiredService<ContentDbContext>()));
        services.AddScoped<IContentReadStore, ContentReadStore>();

        // Fail closed: invalid defaults stop the start-up instead of reaching clients.
        services.AddOptions<AppConfigDefaultsOptions>()
            .Configure(o => configuration.GetSection(AppConfigDefaultsOptions.Section).Bind(o))
            .Validate(o => o.Maps.Count > 0 && AppConfig.IsVersion(o.MinVersion)
                           && o.Maps.All(AppConfig.KnownMaps.Contains) && o.Maps.Contains(o.DefaultMap, StringComparer.Ordinal),
                "Content:AppConfig needs a major.minor.patch version and known maps that include the default")
            .ValidateOnStart();
        services.AddSingleton<IAppConfigDefaults, AppConfigDefaults>();
        return services;
    }
}
