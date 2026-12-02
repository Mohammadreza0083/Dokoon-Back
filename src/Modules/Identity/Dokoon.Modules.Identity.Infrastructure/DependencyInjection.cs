using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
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

        return services;
    }
}
