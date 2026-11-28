using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.BuildingBlocks.Web.Security;

/// <summary>HTTPS enforcement and trust in the reverse proxy's forwarded headers.</summary>
public static class TransportSetup
{
    private const int DefaultHttpsPort = 443;

    public static IServiceCollection AddDokoonTransportSecurity(this IServiceCollection services)
    {
        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IConfiguration>(ConfigureForwardedHeaders)
            .ValidateOnStart();

        services.AddOptions<HttpsRedirectionOptions>().Configure<IConfiguration>((options, configuration) =>
        {
            options.RedirectStatusCode = StatusCodes.Status308PermanentRedirect;
            // Without a known port the middleware silently stops redirecting.
            options.HttpsPort = configuration.GetValue<int?>("HttpsRedirection:HttpsPort") ?? DefaultHttpsPort;
        });

        return services;
    }

    private static void ConfigureForwardedHeaders(ForwardedHeadersOptions options, IConfiguration configuration)
    {
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        options.ForwardLimit = 1;

        var configured = configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
        foreach (var value in configured.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            options.KnownProxies.Add(IPAddress.TryParse(value, out var address)
                ? address
                : throw new InvalidOperationException("ForwardedHeaders:KnownProxies must contain IP addresses."));
        }

        // With both lists empty ASP.NET Core trusts the headers from ANY caller, so switch them off.
        options.ForwardedHeaders = options.KnownProxies.Count == 0
            ? ForwardedHeaders.None
            : ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    }
}
