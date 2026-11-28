using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;
using Serilog.Sinks.Grafana.Loki;

namespace Dokoon.BuildingBlocks.Web.Observability;

public static class SerilogSetup
{
    private const string AppLabel = "dokoon-api";

    public static IServiceCollection AddDokoonSerilog(this IServiceCollection services)
        => services.AddSerilog(
            (provider, logger) =>
            {
                var configuration = provider.GetRequiredService<IConfiguration>();
                var environment = provider.GetRequiredService<IHostEnvironment>().EnvironmentName;

                logger
                    .MinimumLevel.Information()
                    // Framework request and HttpClient logs include full URLs.
                    .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                    .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
                    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
                    .ReadFrom.Configuration(configuration)
                    .ReadFrom.Services(provider)
                    .Enrich.FromLogContext()
                    // Last, so it also masks what other enrichers added.
                    .Enrich.With<SensitivePropertyMasker>()
                    .WriteTo.Console(new RenderedCompactJsonFormatter());

                var loki = configuration["Serilog:LokiUrl"];
                if (!string.IsNullOrWhiteSpace(loki))
                {
                    logger.WriteTo.GrafanaLoki(
                        loki,
                        labels: [new LokiLabel { Key = "app", Value = AppLabel }, new LokiLabel { Key = "env", Value = environment }]);
                }
            },
            // No static Log.Logger: several hosts (tests) can live in one process.
            preserveStaticLogger: true);
}
