using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.Modules.Promotions.Infrastructure.Persistence;
using Dokoon.Modules.Reviews.Infrastructure.Persistence;
using Dokoon.Modules.Support.Infrastructure;
using Dokoon.Tests.Fixtures;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog.Core;
using Testcontainers.Redis;

namespace Dokoon.Api.IntegrationTests;

/// <summary>
/// The whole application over HTTP with real Postgres (DML-only role) and Redis, every module migrated.
/// E2 and later modules add their DbContext to <see cref="MigrateAsync"/>. Shared with the contract tests.
/// </summary>
public sealed class ApiStackFixture : IAsyncLifetime
{
    /// <summary>The fixed development sign-in code. Synthetic.</summary>
    public const string Code = "4821";

    private readonly PostgresFixture _db = new();
    private readonly RedisContainer _redis = new RedisBuilder("redis:7.4-alpine").Build();
    private readonly Dokoon.Modules.Media.IntegrationTests.SeaweedFixture _storage = new();

    public StubGatewayHandler GatewayHandler { get; } = new();

    public StackApiFactory Api { get; private set; } = null!;

    /// <summary>Creates another api host on the same Postgres, Redis and storage containers.</summary>
    public StackApiFactory CreateSiblingApi(string? ticketTtlSeconds = null) => Api.CreateSibling(ticketTtlSeconds);

    /// <summary>Creates a host with payment test overrides on the same containers.</summary>
    public StackApiFactory CreatePaymentApi(IReadOnlyDictionary<string, string?>? overrides = null,
        Action<IServiceCollection>? configureServices = null, Func<string, HttpMessageHandler>? gatewayHandler = null)
        => Api.CreatePaymentApi(overrides, configureServices, gatewayHandler);

    /// <summary>Connection of the DML-only application role, for seeding test data.</summary>
    public string AppConnection => _db.App;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_db.InitializeAsync().AsTask(), _redis.StartAsync(), _storage.InitializeAsync().AsTask());
        await MigrateAsync(_db.Owner);
        Api = new StackApiFactory(new Dictionary<string, string?>(TestSettings.Valid)
        {
            ["Database:ConnectionString"] = _db.App,
            ["Redis:ConnectionString"] = _redis.GetConnectionString(),
            ["Identity:SmsProvider"] = "Fake",
            ["Identity:FixedOtpCode"] = Code,
            ["Customers:PushTokenHashKey"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)),
            ["Storage:Endpoint"] = _storage.Endpoint,
            ["Storage:PublicEndpoint"] = _storage.Endpoint,
            ["Storage:AccessKey"] = Dokoon.Modules.Media.IntegrationTests.SeaweedFixture.AccessKey,
            ["Storage:SecretKey"] = Dokoon.Modules.Media.IntegrationTests.SeaweedFixture.SecretKey,
            ["Storage:Bucket"] = "dokoon-test",
            ["Payments:CallbackBaseUrl"] = "https://api.example.test",
            ["Payments:ReturnUrl"] = "https://app.example.test/payment-return",
            ["Payments:AllowedReturnUrls:0"] = "https://app.example.test/payment-return",
            ["Payments:AllowedReturnUrls:1"] = "https://panel.loghmechiapp.ir/reports",
            ["Payments:AllowedReturnUrls:2"] = "ir.loghmechiapp.restaurant://reports",
            ["Payments:DebtWebReturnUrl"] = "https://panel.loghmechiapp.ir/reports",
            ["Payments:DebtAndroidReturnUrl"] = "ir.loghmechiapp.restaurant://reports",
            ["Payments:Gateways:Zibal:Merchant"] = "synthetic-zibal-merchant",
            ["Payments:Gateways:Zarinpal:MerchantId"] = "synthetic-zarinpal-merchant",
            ["RateLimiting:Budgets:Upload"] = "100000",
            ["RateLimiting:Budgets:General"] = "100000",
            ["RateLimiting:Budgets:Public"] = "100000",
            ["RateLimiting:Budgets:Otp"] = "100000",
            ["RateLimiting:Budgets:Auth"] = "100000",
        }, gatewayHandler: _ => new FixtureGatewayClientHandler(GatewayHandler));
    }

    private static async Task MigrateAsync(string owner)
    {
        await using (var platform = Dokoon.BuildingBlocks.Infrastructure.Idempotency.PlatformDbContext.Create(owner)) await platform.Database.MigrateAsync();
        await using (var identity = IdentityDbContext.Create(owner)) await identity.Database.MigrateAsync();
        await Dokoon.Modules.Identity.Infrastructure.Otp.OtpSmsJobStorage.InstallAsync(owner);
        await using (var geo = GeoDbContext.Create(owner)) await geo.Database.MigrateAsync();
        await using (var content = Dokoon.Modules.Content.Infrastructure.Persistence.ContentDbContext.Create(owner)) await content.Database.MigrateAsync();
        await using (var media = Dokoon.Modules.Media.Infrastructure.Persistence.MediaDbContext.Create(owner)) await media.Database.MigrateAsync();
        await using (var customers = Dokoon.Modules.Customers.Infrastructure.Persistence.CustomersDbContext.Create(owner)) await customers.Database.MigrateAsync();
        await using (var catalog = Dokoon.Modules.Catalog.Infrastructure.Persistence.CatalogDbContext.Create(owner)) await catalog.Database.MigrateAsync();
        await using (var onboarding = Dokoon.Modules.Onboarding.Infrastructure.Persistence.OnboardingDbContext.Create(owner)) await onboarding.Database.MigrateAsync();
        await using (var ordering = OrderingDbContext.Create(owner)) await ordering.Database.MigrateAsync();
        await using (var dispatch = DispatchDbContext.Create(owner)) await dispatch.Database.MigrateAsync();
        await using (var promotions = PromotionsDbContext.Create(owner)) await promotions.Database.MigrateAsync();
        await using (var reviews = ReviewsDbContext.Create(owner)) await reviews.Database.MigrateAsync();
        await using (var notifications = NotificationsDbContext.Create(owner)) await notifications.Database.MigrateAsync();
        await using (var support = SupportDbContext.Create(owner)) await support.Database.MigrateAsync();
        await using (var payments = PaymentsDbContext.Create(owner)) await payments.Database.MigrateAsync();
        await using (var finance = Dokoon.Modules.Finance.Infrastructure.FinanceDbContext.Create(owner)) await finance.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (Api is not null) await Api.DisposeAsync();
        GatewayHandler.Dispose();
        await _redis.DisposeAsync();
        await _storage.DisposeAsync();
        await _db.DisposeAsync();
    }

    // Each named client owns its transport wrapper, while the fixture owns the shared script.
    private sealed class FixtureGatewayClientHandler(StubGatewayHandler handler) : HttpMessageHandler
    {
        private readonly HttpMessageInvoker _transport = new(handler, disposeHandler: false);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _transport.SendAsync(request, cancellationToken);

        protected override void Dispose(bool disposing)
        {
            if (disposing) _transport.Dispose();
            base.Dispose(disposing);
        }
    }

    public static string NewPhone()
        => "0912" + Random.Shared.Next(0, 9_999_999).ToString("D7", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A client signed in to the given app (customer, restaurant or courier bearer).</summary>
    public async Task<HttpClient> SignedInAsync(string app = "customer", string? phone = null)
    {
        var (request, verify) = app switch
        {
            "customer" => ("/v1/auth/otp/request", "/v1/auth/otp/verify"),
            "restaurant" => ("/v1/r/auth/otp/request", "/v1/r/auth/otp/verify"),
            _ => throw new ArgumentOutOfRangeException(nameof(app), app, "Bearer sign-in exists for customer and restaurant."),
        };

        var c = Api.Client();
        phone ??= NewPhone();
        (await c.PostAsJsonAsync(request, new { phone })).StatusCode.ShouldBe(HttpStatusCode.OK);
        var res = await c.PostAsJsonAsync(verify, new { phone, code = Code });
        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var token = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    /// <summary>A client signed in to the courier app: the session travels in the __Host- cookie.</summary>
    public async Task<HttpClient> CourierSignedInAsync()
    {
        var c = Api.Client();
        var phone = NewPhone();
        (await c.PostAsJsonAsync("/v1/c/auth/otp", new { phone })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var res = await c.PostAsJsonAsync("/v1/c/auth/verify", new { phone, code = Code });
        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var session = res.Headers.GetValues("Set-Cookie").Single(h => h.StartsWith("__Host-loghmechi_session=", StringComparison.Ordinal)).Split(';')[0];
        c.DefaultRequestHeaders.Add("Cookie", session);
        return c;
    }
}

public sealed class StackApiFactory(IReadOnlyDictionary<string, string?> settings, bool receiveOnly = false,
    Action<IServiceCollection>? configureServices = null, Func<string, HttpMessageHandler>? gatewayHandler = null)
    : WebApplicationFactory<Program>
{
    public CollectingSink Logs { get; } = new();

    internal StackApiFactory CreateSibling(string? ticketTtlSeconds)
    {
        var siblingSettings = new Dictionary<string, string?>(settings);
        if (ticketTtlSeconds is not null)
        {
            siblingSettings["Ordering:StreamTicketTtlSeconds"] = ticketTtlSeconds;
        }
        return new StackApiFactory(siblingSettings, receiveOnly: true, gatewayHandler: gatewayHandler);
    }

    internal StackApiFactory CreatePaymentApi(IReadOnlyDictionary<string, string?>? overrides,
        Action<IServiceCollection>? services, Func<string, HttpMessageHandler>? handler)
    {
        var paymentSettings = new Dictionary<string, string?>(settings);
        if (overrides is not null)
        {
            foreach (var (key, value) in overrides) paymentSettings[key] = value;
        }

        return new StackApiFactory(paymentSettings, configureServices: services, gatewayHandler: handler ?? gatewayHandler);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        foreach (var (k, v) in settings) builder.UseSetting(k, v);
        builder.ConfigureTestServices(s =>
        {
            if (receiveOnly)
            {
                // The cross-instance receiver must never dispatch the writer's outbox row itself.
                Type[] dispatchers = [typeof(OutboxDispatcher<OrderingDbContext>), typeof(OutboxDispatcher<DispatchDbContext>), typeof(OutboxDispatcher<PromotionsDbContext>), typeof(OutboxDispatcher<ReviewsDbContext>), typeof(OutboxDispatcher<NotificationsDbContext>), typeof(OutboxDispatcher<Dokoon.Modules.Catalog.Infrastructure.Persistence.CatalogDbContext>), typeof(OutboxDispatcher<SupportDbContext>), typeof(OutboxDispatcher<PaymentsDbContext>)];
                foreach (var descriptor in s.Where(service => service.ServiceType == typeof(IHostedService)
                    && (dispatchers.Contains(service.ImplementationType) || dispatchers.Contains(service.ImplementationFactory?.Method.ReturnType))).ToArray())
                    s.Remove(descriptor);
            }
            if (gatewayHandler is not null)
            {
                foreach (var name in new[] { "payments-zibal", "payments-zarinpal" })
                    s.AddHttpClient(name).ConfigurePrimaryHttpMessageHandler(() => gatewayHandler(name));
            }

            configureServices?.Invoke(s);
            s.AddSingleton<ILogEventSink>(Logs);
            s.AddSingleton<IStartupFilter, RemoteIpFromHeader>();
        });
    }

    /// <summary>A client with its own address, so per-address throttles of one test never meet another's.</summary>
    public HttpClient Client()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions
        { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false, HandleCookies = false });
        client.DefaultRequestHeaders.Add(RemoteIpFromHeader.Header, $"10.{Random.Shared.Next(256)}.{Random.Shared.Next(256)}.{Random.Shared.Next(1, 255)}");
        return client;
    }

    private sealed class RemoteIpFromHeader : IStartupFilter
    {
        public const string Header = "X-Test-Remote-IP";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((ctx, n) =>
            {
                if (ctx.Request.Headers.TryGetValue(Header, out var ip)) ctx.Connection.RemoteIpAddress = IPAddress.Parse(ip!);
                return n(ctx);
            });
            next(app);
        };
    }
}
