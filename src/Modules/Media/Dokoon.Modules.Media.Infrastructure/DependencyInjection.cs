using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Application.UploadImage;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Media.Domain;
using Dokoon.Modules.Media.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Media.Infrastructure;

public static class DependencyInjection
{
    public const string ModuleKey = "Media";

    /// <summary>
    /// The "Storage" settings are validated by the host at start-up (fail-closed); here they are only read.
    /// Everything resolves lazily, so tests that override settings keep working.
    /// </summary>
    public static IServiceCollection AddMediaInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddDbContext<MediaDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            MediaDbContext.SchemaName,
            typeof(MediaDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(ModuleKey, (sp, _) => new EfUnitOfWork<MediaDbContext>(sp.GetRequiredService<MediaDbContext>()));

        services.AddScoped<UploadRepository>();
        services.AddScoped<IUploadRepository>(sp => sp.GetRequiredService<UploadRepository>());
        services.AddScoped<IUploadQuery>(sp => sp.GetRequiredService<UploadRepository>());
        services.AddScoped<IImagePublisher, ImagePublisher>();
        services.AddScoped<IBannerImagePublisher, ImagePublisher>();
        services.AddScoped<IPrivateImageIngest, PrivateImageIngest>();
        services.AddSingleton<IImageProcessor>(_ => new ThrottledImageProcessor(new SkiaImageProcessor(), MediaPolicy.MaxConcurrentDecodes));
        services.AddSingleton<IObjectStorage>(sp => new S3ObjectStorage(
            configuration.GetSection("Storage").Get<MediaStorageOptions>() ?? throw new InvalidOperationException("Storage settings are required."),
            sp.GetService<TimeProvider>()));
        services.AddHostedService(sp => new StorageBucketInitializer(
            () => sp.GetRequiredService<IObjectStorage>(), sp.GetRequiredService<ILogger<StorageBucketInitializer>>()));
        services.AddHostedService(sp => new OrphanObjectCleanup(
            sp.GetRequiredService<IServiceScopeFactory>(), () => sp.GetRequiredService<IObjectStorage>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<OrphanObjectCleanup>>()));
        return services;
    }
}
