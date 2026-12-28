using Dokoon.Api.Health;
using Dokoon.Api.Options;
using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Idempotency;
using Dokoon.BuildingBlocks.Infrastructure.Idempotency;
using Dokoon.BuildingBlocks.Web;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Observability;
using Dokoon.BuildingBlocks.Web.OpenApi;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Catalog.Application.Discovery;
using Dokoon.Modules.Catalog.Endpoints;
using Dokoon.Modules.Content.Application;
using Dokoon.Modules.Content.Endpoints;
using Dokoon.Modules.Customers.Application.Me;
using Dokoon.Modules.Customers.Endpoints;
using Dokoon.Modules.Dispatch.Application.Presence;
using Dokoon.Modules.Dispatch.Endpoints;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Endpoints;
using Dokoon.Modules.Geo.Application.GetCities;
using Dokoon.Modules.Geo.Endpoints;
using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Endpoints;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Dokoon.Modules.Media.Application.UploadImage;
using Dokoon.Modules.Media.Endpoints;
using Dokoon.Modules.Media.Infrastructure;
using Dokoon.Modules.Notifications.Application.Inbox;
using Dokoon.Modules.Notifications.Endpoints;
using Dokoon.Modules.Onboarding.Application.Registration;
using Dokoon.Modules.Onboarding.Endpoints;
using Dokoon.Modules.Ordering.Application.Checkout;
using Dokoon.Modules.Ordering.Endpoints;
using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.Modules.Payments.Endpoints;
using Dokoon.Modules.Promotions.Application.Promos;
using Dokoon.Modules.Promotions.Endpoints;
using Dokoon.Modules.Reviews.Application;
using Dokoon.Modules.Reviews.Endpoints;
using Dokoon.Modules.Support.Application;
using Dokoon.Modules.Support.Endpoints;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Options;

if (args is [HealthProbe.Argument])
{
    return await HealthProbe.RunAsync();
}

if (args is [OtpSmsJobStorage.InstallArgument])
{
    await OtpSmsJobStorage.InstallAsync(Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
        ?? throw new InvalidOperationException("Database__MigrationConnectionString is required."));
    return 0;
}


if (args is [MediaSelfTest.Switch])
{
    return MediaSelfTest.Run(Console.Out);
}

var builder = WebApplication.CreateBuilder(args);

var dataProtection = builder.Services.AddDataProtection().SetApplicationName("Dokoon");
if (builder.Configuration["DataProtection:KeyRingPath"] is { Length: > 0 } keyRing)
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keyRing));
}

// Real modules are listed here, one line each.
IModule[] modules = [new IdentityModule(), new GeoModule(), new ContentModule(), new MediaModule(), new CustomersModule(), new CatalogModule(), new OnboardingModule(), new OrderingModule(), new DispatchModule(), new PromotionsModule(), new ReviewsModule(), new NotificationsModule(), new SupportModule(), new PaymentsModule(), new FinanceModule()];

builder.Services.AddProblemDetails(DokoonProblemDetails.Configure);
// Binding failures answer 400 through the status-code pages instead of throwing.
builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
builder.Services.AddAuthentication(OpaqueTokenDefaults.Scheme)
    .AddScheme<AuthenticationSchemeOptions, OpaqueTokenAuthenticationHandler>(OpaqueTokenDefaults.Scheme, null);
builder.Services.AddAuthorization(AuthorizationPolicies.Configure);
builder.Services.AddDokoonOpenApi();
builder.Services.AddDokoonTransportSecurity();
builder.Services.AddDokoonCors();
builder.Services.AddDokoonRateLimiting();
builder.Services.AddDokoonAntiforgery();
builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);
builder.Services.AddMediator(o => o.ServiceLifetime = ServiceLifetime.Scoped);
builder.Services.AddDokoonApplication(typeof(RequestOtpCommand).Assembly, typeof(GetCitiesQuery).Assembly, typeof(GetAppConfigQuery).Assembly,
    typeof(UploadImageCommand).Assembly, typeof(GetMeQuery).Assembly, typeof(ListRestaurantsQuery).Assembly, typeof(SubmitRestaurantRegistrationCommand).Assembly,
    typeof(QuoteCheckoutQuery).Assembly, typeof(SetCourierStatusCommand).Assembly, typeof(ListPromosQuery).Assembly, typeof(GetFoodReviewsQuery).Assembly, typeof(ListNotificationsQuery).Assembly, typeof(GetTicketQuery).Assembly, typeof(TestBrowserGateway).Assembly, typeof(GetRestaurantReportQuery).Assembly);
builder.Services.AddDokoonSettings();
builder.Services.AddScoped(sp => PlatformDbContext.Create(sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString!));
builder.Services.AddScoped<IIdempotencyStore, IdempotencyStore>();
builder.Services.AddDokoonSerilog();
builder.Services.AddDokoonHealthChecks();

foreach (var module in modules)
{
    module.AddServices(builder.Services, builder.Configuration, builder.Environment);
    builder.Services.AddSingleton(module);
}

var app = builder.Build();

// Order is a security property.
app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>(); // before the redirect, so even a 308 carries them
if (!app.Environment.IsDevelopment())
{
    // Container health probes speak plain HTTP.
    app.UseWhen(c => !ProbeRoutes.Matches(c.Request.Path), branch => branch.UseHttpsRedirection());
}

app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = ex => ex switch
    {
        BadHttpRequestException bad => bad.StatusCode,
        ConcurrencyConflictException => StatusCodes.Status409Conflict, // a lost race, not a server fault
        _ => StatusCodes.Status500InternalServerError,
    },
});
app.UseStatusCodePages();
app.UseMiddleware<RequestLoggingMiddleware>();
app.UseCors();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(25) });
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.Use(async (context, next) =>
{
    var limit = context.GetEndpoint()?.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize;
    if (limit is not null && context.Request.ContentLength > limit)
    {
        context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
        return;
    }

    await next(context);
});

app.MapDokoonHealthChecks();
app.MapDokoonApiDocs();

var v1 = app.MapGroup("/v1");
v1.AddEndpointFilter<CookieCsrfFilter>();
foreach (var module in app.Services.GetServices<IModule>())
{
    module.MapEndpoints(v1);
}

// Without this, the fallback policy would answer 401 for routes that do not exist.
app.MapFallback("{*path}", () => CommonErrors.NotFound.ToProblem()).AllowAnonymous().ExcludeFromDescription();

// Not RunAsync: it disposes the host when start-up validation fails, which races with test hosts
// that are still reading app.Services and hides the real error. A failed start still ends the process.
await app.StartAsync();
await app.WaitForShutdownAsync();
await app.DisposeAsync();
return 0;

/// <summary>Entry point, public so the HTTP tests can host the application.</summary>
public partial class Program;
