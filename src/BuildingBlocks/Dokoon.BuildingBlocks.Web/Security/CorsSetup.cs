using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.BuildingBlocks.Web.Security;

public static class CorsSetup
{
    public static string[] AllowedOrigins(IConfiguration configuration)
        => configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

    /// <summary>An explicit allow-list only; the host validates its entries at start-up.</summary>
    public static IServiceCollection AddDokoonCors(this IServiceCollection services)
    {
        services.AddCors();
        services.AddOptions<CorsOptions>().Configure<IConfiguration>((options, configuration) =>
            options.AddDefaultPolicy(policy => policy
                .WithOrigins(AllowedOrigins(configuration))
                .AllowCredentials()
                .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
                .WithHeaders("Authorization", "Content-Type", "Idempotency-Key", SessionCookie.CsrfHeader, SessionCookie.ClientHeader, "X-Correlation-Id")
                .WithExposedHeaders("X-Correlation-Id", "Retry-After")));
        return services;
    }
}
