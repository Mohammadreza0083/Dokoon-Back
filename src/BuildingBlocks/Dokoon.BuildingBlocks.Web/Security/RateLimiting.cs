using System.Globalization;
using System.Threading.RateLimiting;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.BuildingBlocks.Web.Security;

public static class RateLimitPolicies
{
    public const string CourierLocation = "courier-location";
    public const string General = "general";
    public const string Public = "public";
    public const string Otp = "otp";
    public const string Auth = "auth";
    public const string Promo = "promo";
    public const string Review = "review";
    public const string PartnerRequest = "partner-request";
    public const string Upload = "upload";
    public const string RegisterDevice = "register-device";

    /// <summary>Five registrations per user per hour.</summary>
    public const string Registration = "registration";

    /// <summary>Sixty fleet writes per manager per hour.</summary>
    public const string FleetWrite = "fleet-write";
    public const string Checkout = "checkout";
}

/// <summary>Requests per minute and client address, from "RateLimiting:Budgets".</summary>
public sealed class RateLimitBudgets
{
    public int General { get; set; } = 300;
    public int Public { get; set; } = 120;
    public int Otp { get; set; } = 10;
    public int Auth { get; set; } = 10;
    public int Promo { get; set; } = 10;
    public int Review { get; set; } = 10;
    public int PartnerRequest { get; set; } = 5;
    public int Upload { get; set; } = 20;
    public int RegisterDevice { get; set; } = 10;
    public int Registration { get; set; } = 5;
    public int FleetWrite { get; set; } = 60;
    public int Checkout { get; set; } = 10;

    internal bool AllPositive => new[] { General, Public, Otp, Auth, Promo, Review, PartnerRequest, Upload, RegisterDevice, Registration, FleetWrite, Checkout }.All(b => b > 0);
}

/// <summary>
/// Limits are held in memory, so they are per instance. Guessable targets (a phone number, a code)
/// also need a per-target limit in their handler: an attacker can rotate addresses.
/// </summary>
public static partial class RateLimitingSetup
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private static readonly (string Policy, Func<RateLimitBudgets, int> Budget)[] Named =
    [
        (RateLimitPolicies.Public, b => b.Public),
        (RateLimitPolicies.Otp, b => b.Otp),
        (RateLimitPolicies.Auth, b => b.Auth),
        (RateLimitPolicies.Promo, b => b.Promo),
        (RateLimitPolicies.Review, b => b.Review),
        (RateLimitPolicies.PartnerRequest, b => b.PartnerRequest),
        (RateLimitPolicies.Upload, b => b.Upload),
        (RateLimitPolicies.RegisterDevice, b => b.RegisterDevice),
        (RateLimitPolicies.Checkout, b => b.Checkout),
    ];

    public static IServiceCollection AddDokoonRateLimiting(this IServiceCollection services)
    {
        services.AddOptions<RateLimitBudgets>()
            .BindConfiguration("RateLimiting:Budgets")
            .Validate(b => b.AllPositive, "RateLimiting:Budgets values must be positive")
            .ValidateOnStart();

        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Global, so a new endpoint is covered without anyone remembering. Health probes are exempt.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                ProbeRoutes.Matches(context.Request.Path)
                    ? RateLimitPartition.GetNoLimiter("health")
                    : PerClient(context, RateLimitPolicies.General, b => b.General));

            // RateLimitPolicies.General is the global limiter; naming it on an endpoint costs nothing extra.
            options.AddPolicy(RateLimitPolicies.General, _ => RateLimitPartition.GetNoLimiter("global-covers-it"));
            foreach (var (policy, budget) in Named)
            {
                options.AddPolicy(policy, context => PerClient(context, policy, budget));
            }

            // Per authenticated user, hourly: the address is shared by many people and rotates easily.
            options.AddPolicy(RateLimitPolicies.Registration, context =>
                PerUser(context, RateLimitPolicies.Registration, TimeSpan.FromHours(1), b => b.Registration));
            options.AddPolicy(RateLimitPolicies.FleetWrite, context =>
                PerUser(context, RateLimitPolicies.FleetWrite, TimeSpan.FromHours(1), b => b.FleetWrite));

            // One location report per user per three seconds: the app sends a heartbeat, not a stream.
            options.AddPolicy(RateLimitPolicies.CourierLocation, context =>
                PerUser(context, RateLimitPolicies.CourierLocation, TimeSpan.FromSeconds(3), _ => 1));

            options.OnRejected = RejectAsync;
        });
    }

    private static RateLimitPartition<string> PerClient(HttpContext context, string policy, Func<RateLimitBudgets, int> budget)
    {
        // The address is meaningful only after the trusted-proxy handling.
        var client = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var limit = budget(context.RequestServices.GetRequiredService<IOptions<RateLimitBudgets>>().Value);
        return RateLimitPartition.GetFixedWindowLimiter(
            $"{policy}:{client}",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = Window, QueueLimit = 0 });
    }

    private static RateLimitPartition<string> PerUser(HttpContext context, string policy, TimeSpan window, Func<RateLimitBudgets, int> budget)
    {
        var user = AccessClaims.UserIdOf(context.User);
        var key = user != Guid.Empty ? user.ToString() : context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var limit = budget(context.RequestServices.GetRequiredService<IOptions<RateLimitBudgets>>().Value);
        return RateLimitPartition.GetFixedWindowLimiter(
            $"{policy}:{key}",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window, QueueLimit = 0 });
    }

    private static async ValueTask RejectAsync(OnRejectedContext rejected, CancellationToken ct)
    {
        var context = rejected.HttpContext;
        var retryAfter = rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? wait : Window;
        context.Response.Headers.RetryAfter =
            Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);

        var policy = context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName
                     ?? RateLimitPolicies.General;
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Dokoon.Security.RateLimiting");
        LogRejected(logger, policy, context.Request.Path.Value);

        await CommonErrors.RateLimited.ToProblem().ExecuteAsync(context);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rate limit exceeded for {Policy} on {Path}")]
    private static partial void LogRejected(ILogger logger, string policy, string? path);
}
