using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Infrastructure.Security;
using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Onboarding.Application;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Application.Admin;
using Dokoon.Modules.Onboarding.Application.Registration;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Infrastructure.Partners;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Mediator;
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
        services.AddOptions<FieldEncryptionStartup>()
            .Validate(_ => !environment.IsProduction() || FieldEncryption.IsEnvironmentValid(), "Field encryption environment keys are missing or invalid.")
            .ValidateOnStart();
        services.AddDbContext<OnboardingDbContext>((_, options) => options.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            OnboardingDbContext.SchemaName,
            typeof(OnboardingDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(Name, (sp, _) => new EfUnitOfWork<OnboardingDbContext>(sp.GetRequiredService<OnboardingDbContext>()));
        services.AddScoped<IRestaurantApplications, RestaurantApplications>();
        services.AddScoped<IRestaurantTermsAcceptance, RestaurantTermsAcceptance>();
        services.AddScoped<IRestaurantTermsConfirmation, RestaurantTermsConfirmation>();
        services.AddScoped<IAdminRestaurantApplications, AdminRestaurantApplications>();
        services.AddScoped<IPartnerDocuments, PartnerDocuments>();
        services.AddScoped<ICouriers, Couriers>();
        services.AddScoped<IFleets, Fleets>();
        services.AddScoped<IShebaChangeRequests, ShebaChangeRequests>();
        services.AddScoped<IAdminShebaRequests, AdminShebaRequests>();
        services.AddScoped<PayoutAccounts>();
        services.AddScoped<IPayoutAccounts>(sp => sp.GetRequiredService<PayoutAccounts>());
        services.AddScoped<IPayoutAccountStore>(sp => sp.GetRequiredService<PayoutAccounts>());
        services.AddScoped<IShebaHolderLookup, UnavailableShebaHolderLookup>();
        services.AddScoped<IPartnerStatusQuery, PartnerStatusQuery>();
        services.AddScoped<IFleetManagerQuery, FleetManagerQuery>();
        services.AddScoped<IRestaurantPayoutInfo, RestaurantPayoutInfo>();
        services.AddScoped<ICourierDirectory, CourierDirectory>();
        services.AddScoped<IDashboardCourierRoster, DashboardCourierRoster>();
        services.AddScoped<ICourierStatementBeneficiaries, CourierStatementBeneficiaries>();
        services.AddScoped<AdminCourierStore>();
        services.AddScoped<IAdminCourierStore>(sp => sp.GetRequiredService<AdminCourierStore>());
        services.AddScoped<IAdminCourierReviewStore>(sp => sp.GetRequiredService<AdminCourierStore>());
        services.AddScoped<ICityCourierRoster>(sp => sp.GetRequiredService<AdminCourierStore>());
        services.AddScoped<AdminCourierDocuments>();
        services.AddScoped<IAdminCourierDirectory, CourierDirectory>();
        services.AddScoped<IndependentCourierReviewer>();
        services.AddScoped<ICourierDocumentExpiryStore, CourierDocumentExpiryStore>();
        services.AddScoped<CourierDocumentExpiryScanner>();
        services.AddHostedService<CourierDocumentExpiryJob>();
        services.AddOutboxDispatcher<OnboardingDbContext>();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        OnboardingEndpoints.Map(v1);
        AdminCourierEndpoints.Map(v1);
        AdminRegistrationEndpoints.Map(v1);
        AdminShebaEndpoints.Map(v1);
        AdminPayoutAccountEndpoints.Map(v1);
    }
}

internal sealed class FieldEncryptionStartup
{
    public FieldEncryptionStartup()
    {
    }
}
