using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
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

        services.AddScoped<IOtpChallengeRepository, OtpChallengeRepository>();
        services.AddScoped<IOtpAttemptGate, OtpAttemptGate>();
        services.AddSingleton<IOtpHasher, OtpHasher>();
        services.AddScoped<OtpVerifier>();

        services.AddSingleton<IOtpCodeGenerator>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<IdentityOptions>>().Value;
            return !string.IsNullOrWhiteSpace(options.FixedOtpCode) && IdentityOptions.FixedCodeAllowed(environment)
                ? new FixedOtpCodeGenerator(options.FixedOtpCode)
                : new RandomOtpCodeGenerator();
        });

        services.AddSingleton<FakeSmsSender>();
        services.AddSingleton<ISmsSender>(sp => sp.GetRequiredService<IOptions<IdentityOptions>>().Value.SmsProvider switch
        {
            IdentityOptions.KavenegarSmsProvider => new KavenegarSmsSender(),
            _ => sp.GetRequiredService<FakeSmsSender>(),
        });

        AddSessions(services, configuration);
        AddAdmins(services, configuration);
        return services;
    }

    private static void AddAdmins(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AdminOptions>().Configure(o => configuration.GetSection(AdminOptions.Section).Bind(o));
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddScoped<IAdminUserRepository, AdminUserRepository>();
        services.AddScoped<IAdminLockout, AdminLockout>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IAdminSetupTokens, AdminSetupTokens>();
        services.AddScoped<IPermissionChecker, AdminPermissionChecker>();
        // E3 T4: the implementation registers AdminBootstrapper as a hosted service.
    }

    private static void AddSessions(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<ITokenService, TokenService>();

        // Redis connects on first use and is only a cache in front of Postgres.
        services.AddSingleton(_ => new SessionRedis(
            configuration["Redis:ConnectionString"] ?? throw new InvalidOperationException("Redis:ConnectionString is required.")));
        services.AddSingleton<ISessionCache, RedisSessionCache>();

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<ISessionLookup, SessionLookup>();
        services.AddScoped<ISessionRevoker, SessionRevoker>();
        services.AddScoped<Dokoon.Modules.Identity.Contracts.IUserDirectory, UserDirectory>();
        services.AddScoped<InboxGuard<IdentityDbContext>>();
        services.AddScoped<IMessageInbox, IdentityMessageInbox>();
        services.AddScoped<IIntegrationEventConsumer<SubjectSuspended>, SubjectSuspendedConsumer>();
        services.AddScoped<IIntegrationEventConsumer<SubjectReinstated>, SubjectReinstatedConsumer>();
        // E3 T1: the SubjectSuspended/SubjectReinstated consumers are registered by the implementation.
        services.AddScoped<SessionIssuer>();
        services.AddSingleton<IPartnerStatusReader, PendingPartnerStatusReader>();
        services.AddScoped<IAccessTokenValidator, OpaqueSessionValidator>();
    }
}
