using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Dokoon.Modules.Identity.Infrastructure.Maintenance;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Sessions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Infrastructure;

public static class DependencyInjection
{
    public const string ModuleKey = "Identity";

    /// <summary>
    /// Everything is resolved lazily: the host reads configuration only after Build(), so tests that
    /// override settings keep working, and start-up never opens a database connection.
    /// </summary>
    public static IServiceCollection AddIdentityInfrastructure(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        services.AddSingleton<IValidateOptions<IdentityOptions>>(new IdentityOptionsValidator(environment));
        services.AddOptions<IdentityOptions>()
            .Configure(o => configuration.GetSection(IdentityOptions.Section).Bind(o))
            .ValidateOnStart();

        void UseDatabase(DbContextOptionsBuilder builder)
            => builder.UseDokoonPostgres(
                configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
                IdentityDbContext.SchemaName,
                typeof(IdentityDbContext).Assembly);

        // The factory serves the attempt gate: its own connection, outside the command's transaction.
        services.AddDbContextFactory<IdentityDbContext>(UseDatabase, ServiceLifetime.Scoped);
        services.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<IdentityDbContext>>().CreateDbContext());
        services.AddKeyedScoped<IUnitOfWork>(ModuleKey, (sp, _) => new EfUnitOfWork<IdentityDbContext>(sp.GetRequiredService<IdentityDbContext>()));

        services.AddScoped<OtpChallengeRepository>();
        services.AddScoped<IOtpChallengeRepository>(sp => sp.GetRequiredService<OtpChallengeRepository>());
        services.AddScoped<IAdminWebChallengeLookup>(sp => sp.GetRequiredService<OtpChallengeRepository>());
        services.AddScoped<IOtpAttemptGate, OtpAttemptGate>();
        services.AddSingleton<IOtpHasher, OtpHasher>();
        services.AddScoped<OtpVerifier>();
        services.AddScoped<IStepUpOtp, StepUpOtp>();

        services.AddSingleton<IOtpCodeGenerator>(sp =>
        {
            // Reads the raw setting instead of the validated options: the generator is also resolved
            // by tests that configure only a fixed code and a database. Host start-up still validates
            // the full Identity options (fail-closed), so production stays guarded.
            var fixedCode = configuration[$"{IdentityOptions.Section}:FixedOtpCode"];
            return !string.IsNullOrWhiteSpace(fixedCode) && IdentityOptions.FixedCodeAllowed(environment)
                ? new FixedOtpCodeGenerator(fixedCode)
                : new RandomOtpCodeGenerator();
        });

        services.AddSingleton<FakeSmsSender>();
        // The Kavenegar key is part of the URL path: its client logs nothing (E3 T5).
        services.AddHttpClient<KavenegarSmsSender>(c => c.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
        services.AddHttpClient<SmsIrSmsSender>(c => c.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();
        services.AddTransient(sp => sp.GetRequiredService<IOptions<IdentityOptions>>().Value.Sms);
        services.AddTransient(sp => sp.GetRequiredService<IOptions<IdentityOptions>>().Value.Kavenegar);
        services.AddTransient(sp => sp.GetRequiredService<IOptions<IdentityOptions>>().Value.SmsIr);
        services.AddTransient<Dokoon.Modules.Identity.Contracts.ITransactionalSms, TransactionalSms>();
        services.AddTransient<ISmsSender>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<IdentityOptions>>().Value;
            var primary = SmsSender(sp, options.SmsProvider);
            return string.IsNullOrWhiteSpace(options.SmsFallbackProvider)
                ? primary
                : new FallbackSmsSender(primary, SmsSender(sp, options.SmsFallbackProvider), sp.GetRequiredService<ILogger<FallbackSmsSender>>());
        });
        services.AddDataProtection();
        services.AddSingleton<IOtpCodeProtector, DataProtectionOtpCodeProtector>();
        services.AddOtpSmsJobs(configuration);
        services.AddOutboxDispatcher<IdentityDbContext>();
        services.AddHostedService(sp => new IdentityCleanup(
            sp.GetRequiredService<IServiceScopeFactory>(), sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<IdentityCleanup>>()));

        AddSessions(services, configuration);
        AddAdmins(services, configuration);
        return services;
    }

    private static ISmsSender SmsSender(IServiceProvider sp, string provider) => provider switch
    {
        IdentityOptions.KavenegarSmsProvider => sp.GetRequiredService<KavenegarSmsSender>(),
        IdentityOptions.SmsIrSmsProvider => sp.GetRequiredService<SmsIrSmsSender>(),
        _ => sp.GetRequiredService<FakeSmsSender>(),
    };

    private static void AddAdmins(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AdminOptions>().Configure(o => configuration.GetSection(AdminOptions.Section).Bind(o));
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<AdminPasswordCheck>();
        services.AddScoped<AdminPanelAccess>();
        services.AddScoped<IAdminWebProfiles>(sp => sp.GetRequiredService<AdminPanelAccess>());
        services.AddScoped<IAdminCityScope>(sp => sp.GetRequiredService<AdminPanelAccess>());
        services.AddScoped<IAdminRiskConfirmation>(sp => sp.GetRequiredService<AdminPanelAccess>());
        services.AddSingleton<IValidateOptions<AdminPanelOptions>, AdminPanelOptionsValidator>();
        services.AddOptions<AdminPanelOptions>().BindConfiguration(AdminPanelOptions.Section).ValidateOnStart();
        services.AddScoped<IAdminUserRepository, AdminUserRepository>();
        services.AddScoped<IAdminLockout, AdminLockout>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IAdminAuditReportStore, AdminAuditReportStore>();
        services.AddScoped<IAdminAccountStore, AdminAccountStore>();
        services.AddScoped<IAdminActorNames, AdminAuditReportStore>();
        services.AddScoped<Dokoon.Modules.Identity.Contracts.IAdminAuditLog, AdminAuditLog>();
        services.AddScoped<IAdminSetupTokens, AdminSetupTokens>();
        services.AddScoped<IPermissionChecker, AdminPermissionChecker>();
        services.AddHostedService<AdminBootstrapper>();
    }

    private static void AddSessions(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<ITokenService, TokenService>();

        // Redis connects on first use and is only a cache in front of Postgres.
        services.AddSingleton(_ => new SessionRedis(
            configuration["Redis:ConnectionString"] ?? throw new InvalidOperationException("Redis:ConnectionString is required.")));
        services.AddSingleton<ISessionCache, RedisSessionCache>();

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<Dokoon.Modules.Identity.Contracts.IUserProvisioning, UserProvisioning>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<ISessionLookup, SessionLookup>();
        services.AddScoped<ISessionRevoker, SessionRevoker>();
        services.AddScoped<Dokoon.Modules.Identity.Contracts.IUserDirectory, UserDirectory>();
        services.AddScoped<Dokoon.Modules.Identity.Contracts.IAdminCustomerDirectory, AdminCustomerDirectory>();
        services.AddScoped<InboxGuard<IdentityDbContext>>();
        services.AddScoped<IMessageInbox, IdentityMessageInbox>();
        services.AddScoped<IIntegrationEventConsumer<SubjectSuspended>, SubjectSuspendedConsumer>();
        services.AddScoped<IIntegrationEventConsumer<SubjectReinstated>, SubjectReinstatedConsumer>();
        services.AddScoped<IIntegrationEventConsumer<Dokoon.Modules.Onboarding.Contracts.ShebaChangeDecided>, ShebaChangeAuditConsumer>();
        services.AddScoped<IIntegrationEventConsumer<Dokoon.Modules.Onboarding.Contracts.CourierAccessRevoked>, CourierAccessRevokedConsumer>();
        // E3 T1: the SubjectSuspended/SubjectReinstated consumers are registered by the implementation.
        services.AddScoped<SessionIssuer>();
        // The real status comes from Onboarding through its Contracts; a host without that module
        // (Identity-only integration tests) keeps the historical stand-in instead of failing to build.
        services.AddScoped<IPartnerStatusReader>(sp =>
            sp.GetService<Dokoon.Modules.Onboarding.Contracts.IPartnerStatusQuery>() is { } statuses
                ? new OnboardingPartnerStatusReader(statuses)
                : new PendingPartnerStatusReader());
        services.AddScoped<IAccessTokenValidator, OpaqueSessionValidator>();
        services.AddScoped<IAdminBrowserSessionStatus, AdminBrowserSessionStatus>();
    }
}
