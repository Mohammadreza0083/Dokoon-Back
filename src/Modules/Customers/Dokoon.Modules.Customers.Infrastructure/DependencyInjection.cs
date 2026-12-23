using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Application.Admin;
using Dokoon.Modules.Customers.Application.Favorites;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Customers.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Contracts;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Customers.Infrastructure;

public static class DependencyInjection
{
    public const string ModuleKey = "Customers";

    /// <summary>
    /// DbContext, unit of work (keyed "Customers"), repositories and helpers. Lazily resolved, so tests that
    /// override settings keep working.
    /// </summary>
    public static IServiceCollection AddCustomersInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddDbContext<CustomersDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            CustomersDbContext.SchemaName,
            typeof(CustomersDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(ModuleKey, (sp, _) => new EfUnitOfWork<CustomersDbContext>(sp.GetRequiredService<CustomersDbContext>()));

        services.AddSingleton(_ => configuration.GetSection(CustomersOptions.Section).Get<CustomersOptions>() ?? new CustomersOptions());
        services.AddScoped<ICustomerProfileRepository, CustomerProfileRepository>();
        services.AddScoped<AdminCustomerStore>();
        services.AddScoped<IAdminCustomerStore>(sp => sp.GetRequiredService<AdminCustomerStore>());
        services.AddScoped<ICustomerOrderAccess>(sp => sp.GetRequiredService<AdminCustomerStore>());
        services.AddScoped<AdminCustomerProjection>();
        services.AddScoped<ICustomerContactQuery, CustomerContactQuery>();
        services.AddScoped<ICustomerSettingsRepository, CustomerSettingsRepository>();
        services.AddScoped<IPushDeviceRepository, PushDeviceRepository>();
        services.AddScoped<NotificationDirectory>();
        services.AddScoped<Dokoon.Modules.Customers.Contracts.IPushDeviceDirectory>(sp => sp.GetRequiredService<NotificationDirectory>());
        services.AddScoped<Dokoon.Modules.Customers.Contracts.ICustomerNotificationPreferences>(sp => sp.GetRequiredService<NotificationDirectory>());
        services.AddScoped<Dokoon.Modules.Customers.Contracts.ICustomerNames>(sp => sp.GetRequiredService<NotificationDirectory>());
        services.AddSingleton<IReferralCodeGenerator, ReferralCodeGenerator>();
        services.AddSingleton<IPushTokenProtector, PushTokenProtector>();
        services.AddSingleton<ICustomerActivity, NoCustomerActivity>();
        services.AddSingleton<IInviteTemplate, OptionsInviteTemplate>();
        services.AddDataProtection();
        services.AddScoped<IIntegrationEventConsumer<CustomerSessionsLoggedOut>, RemoveLoggedOutPushDevices>();
        services.AddScoped<IIntegrationEventConsumer<SubjectSuspended>, DeleteCustomerFavorites>();
        services.AddScoped<FavoriteStore>();
        services.AddScoped<IFavoriteStore>(sp => sp.GetRequiredService<FavoriteStore>());
        services.AddScoped<IFavoriteRestaurants>(sp => sp.GetRequiredService<FavoriteStore>());
        services.AddOutboxDispatcher<CustomersDbContext>();
        services.AddHostedService<AccountAnonymizer>();
        services.AddScoped<IAddressRepository, AddressRepository>();
        services.AddScoped<Dokoon.Modules.Customers.Contracts.ICustomerAddressQuery, CustomerAddressQuery>();
        return services;
    }
}
