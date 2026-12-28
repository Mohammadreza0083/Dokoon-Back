using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.Tests.Infrastructure;
using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Testcontainers.Redis;

namespace Dokoon.Modules.Identity.HttpTests;

/// <summary>
/// The whole application over HTTP with real Postgres (through the DML-only role) and Redis.
/// Shared by the HTTP tests and the auth contract tests.
/// </summary>
public sealed class IdentityApiFixture : IAsyncLifetime
{
    /// <summary>The fixed development code. Synthetic; the real generator is random.</summary>
    public const string Code = "4821";

    private readonly PostgresFixture _db = new();
    private readonly RedisContainer _redis = new RedisBuilder("redis:7.4-alpine").Build();
    private readonly List<IdentityApiFactory> _factories = [];

    public IdentityApiFactory Api { get; private set; } = null!;
    public string AppConnection => _db.App;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_db.InitializeAsync().AsTask(), _redis.StartAsync());
        await using (var platform = Dokoon.BuildingBlocks.Infrastructure.Idempotency.PlatformDbContext.Create(_db.Owner))
        {
            await platform.Database.MigrateAsync();
        }

        await using (var owner = IdentityDbContext.Create(_db.Owner))
        {
            await owner.Database.MigrateAsync();
        }

        await using (var onboarding = Dokoon.Modules.Onboarding.Infrastructure.Persistence.OnboardingDbContext.Create(_db.Owner))
        {
            await onboarding.Database.MigrateAsync();
        }

        await Dokoon.Modules.Identity.Infrastructure.Otp.OtpSmsJobStorage.InstallAsync(_db.Owner);

        Api = NewApi();
    }

    /// <summary>A second host on the same databases, for settings such as a tight rate-limit budget.</summary>
    public IdentityApiFactory NewApi(Dictionary<string, string?>? overrides = null)
    {
        var settings = new Dictionary<string, string?>(TestSettings.Valid)
        {
            ["Database:ConnectionString"] = _db.App,
            ["Redis:ConnectionString"] = _redis.GetConnectionString(),
            ["Identity:SmsProvider"] = "Fake",
            ["Identity:FixedOtpCode"] = Code,
            ["RateLimiting:Budgets:General"] = "100000",
            ["RateLimiting:Budgets:Otp"] = "100000",
            ["RateLimiting:Budgets:Auth"] = "100000",
        };
        foreach (var (k, v) in overrides ?? []) settings[k] = v;

        var factory = new IdentityApiFactory(settings);
        _factories.Add(factory);
        return factory;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var factory in _factories) await factory.DisposeAsync();
        await _redis.DisposeAsync();
        await _db.DisposeAsync();
    }

    public static string NewPhone()
        => "0912" + Random.Shared.Next(0, 9_999_999).ToString("D7", System.Globalization.CultureInfo.InvariantCulture);
}

public sealed class IdentityApiFactory(IReadOnlyDictionary<string, string?> settings) : WebApplicationFactory<Program>
{
    public CollectingSink Logs { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        foreach (var (k, v) in settings) builder.UseSetting(k, v);
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<ILogEventSink>(Logs);
            s.AddSingleton<IStartupFilter, RemoteIpFromHeader>();
        });
    }

    /// <summary>
    /// A client with its own client address, so the per-address OTP throttle of one test never meets
    /// another's. Cookies are handled by hand: the tests inspect every Set-Cookie.
    /// </summary>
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

/// <summary>The sign-in steps every test repeats.</summary>
public static class AuthCalls
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static Task<HttpResponseMessage> RequestCode(this HttpClient c, string path, string phone)
        => c.PostAsJsonAsync(path, new { phone }, Ct);

    public static async Task<HttpResponseMessage> SignIn(this HttpClient c, string requestPath, string verifyPath, string phone, string code = IdentityApiFixture.Code)
    {
        (await c.RequestCode(requestPath, phone)).IsSuccessStatusCode.ShouldBeTrue();
        return await c.PostAsJsonAsync(verifyPath, new { phone, code, deviceId = "test-device" }, Ct);
    }

    public static async Task<JsonElement> Json(this HttpResponseMessage res)
        => await res.Content.ReadFromJsonAsync<JsonElement>(Ct);
}
