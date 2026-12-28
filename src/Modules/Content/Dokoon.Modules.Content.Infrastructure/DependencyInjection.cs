using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Contracts;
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
    /// <summary>Empty when unset (the binder appends to a non-empty default); filled with both maps after binding.</summary>
    public List<string> Maps { get; set; } = [];

    /// <summary>Both providers the owner chose, used when the setting names none.</summary>
    public static readonly IReadOnlyList<string> DefaultMaps = ["neshan", "balad"];
    public string DefaultMap { get; set; } = "neshan";
    public Dictionary<string, bool> Features { get; set; } = [];
}

internal sealed class AppConfigDefaults(IOptions<AppConfigDefaultsOptions> options) : IAppConfigDefaults
{
    public AppConfigView Defaults { get; } = Build(options.Value);

    public static bool IsValid(AppConfigDefaultsOptions o)
    {
        try
        {
            _ = Create(o);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static AppConfigView Build(AppConfigDefaultsOptions o)
    {
        var config = Create(o);
        return new AppConfigView(config.MinVersion, config.Maintenance, config.Maps, config.DefaultMap, config.Features);
    }

    private static AppConfig Create(AppConfigDefaultsOptions o) => AppConfig.Create(o.MinVersion, o.Maintenance, o.Maps, o.DefaultMap, o.Features);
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
        services.AddScoped<ContentReadStore>();
        services.AddScoped<IContentReadStore>(sp => sp.GetRequiredService<ContentReadStore>());
        services.AddScoped<IPartnerTerms>(sp => sp.GetRequiredService<ContentReadStore>());
        services.AddScoped<Dokoon.Modules.Content.Contracts.IPartnerDocTypes, PartnerDocTypes>();
        services.AddScoped<IRejectReasons>(sp => (IRejectReasons)sp.GetRequiredService<IContentReadStore>());

        // Fail closed: invalid defaults stop the start-up instead of reaching clients.
        services.AddOptions<AppConfigDefaultsOptions>()
            .Configure(o => configuration.GetSection(AppConfigDefaultsOptions.Section).Bind(o))
            .PostConfigure(o =>
            {
                if (o.Maps.Count == 0)
                {
                    o.Maps.AddRange(AppConfigDefaultsOptions.DefaultMaps);
                }
            })
            // The same rules as a saved configuration, so settings never pass here and then fail on the first request.
            .Validate(AppConfigDefaults.IsValid,
                "Content:AppConfig needs a major.minor.patch version, known maps (each once) that include the default, and feature names of at most 64 characters")
            .ValidateOnStart();
        services.AddSingleton<IAppConfigDefaults, AppConfigDefaults>();
        return services;
    }
}
