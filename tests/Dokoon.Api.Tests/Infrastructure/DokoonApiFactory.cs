using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;

namespace Dokoon.Api.Tests.Infrastructure;

public sealed class DokoonApiFactory : WebApplicationFactory<Program>
{
    private readonly string environment;
    private readonly Dictionary<string, string?>? overrides;

    public DokoonApiFactory() : this("Development") { } // the only public one: xUnit fixtures require it

    internal DokoonApiFactory(string environment, Dictionary<string, string?>? overrides = null)
    {
        this.environment = environment;
        this.overrides = overrides;
    }

    public CollectingSink Logs { get; } = new();

    /// <summary>Tokens the fake validator accepts. Replaces the module's real validator in tests.</summary>
    public FakeAccessTokenValidator Tokens { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        var settings = new Dictionary<string, string?>(TestSettings.Valid);
        foreach (var (k, v) in overrides ?? new Dictionary<string, string?>()) settings[k] = v;
        foreach (var (k, v) in settings) builder.UseSetting(k, v);

        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<IModule, TestModule>();
            s.AddSingleton<ILogEventSink>(Logs);
            s.AddSingleton<IAccessTokenValidator>(Tokens);
            s.AddSingleton<IStartupFilter, TestRemoteIpStartupFilter>();
        });
    }

    public HttpClient Https(bool redirects = false)
        => CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = redirects });

    public HttpClient Http()
        => CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost"), AllowAutoRedirect = false });
}

public static class TestSettings
{
    // Obviously synthetic values. No connection is opened at startup.
    public static readonly IReadOnlyDictionary<string, string?> Valid = new Dictionary<string, string?>
    {
        ["Database:ConnectionString"] = "Host=localhost;Database=dokoon_test;Username=test;Password=test",
        ["Redis:ConnectionString"] = "localhost:6379,abortConnect=false",
        ["Storage:Endpoint"] = "http://localhost:9000",
        ["Storage:AccessKey"] = "test-access",
        ["Storage:SecretKey"] = "test-secret",
        ["Storage:Bucket"] = "dokoon-test",
        ["Storage:PublicEndpoint"] = "https://media.dokoon.test",
        // The only provider that is valid in every environment (Fake is refused in Production).
        ["Identity:SmsProvider"] = "Kavenegar",
        ["Identity:Kavenegar:ApiKey"] = Guid.NewGuid().ToString("N"),
        ["Identity:Kavenegar:Template"] = "test-verify",
        ["Identity:TokenHashKey"] = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()), // synthetic
        ["Customers:PushTokenHashKey"] = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)(i + 100)).ToArray()), // synthetic
        ["HttpsRedirection:HttpsPort"] = "443",
        ["RateLimiting:Budgets:General"] = "1000",
        ["RateLimiting:Budgets:Otp"] = "1000",
    };
}
