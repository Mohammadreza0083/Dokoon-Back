using System.Text.Json;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Infrastructure;
using Dokoon.Modules.Payments.Infrastructure.Gateways;
using Dokoon.SharedKernel;
using Dokoon.Tests.Fixtures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Dokoon.Modules.Payments.Tests;

public sealed class ZibalGatewayTests
{
    private const string TrackId = "4180275319";
    private const string RequestPath = "/v1/request";
    private const string VerifyPath = "/v1/verify";
    private const string InquiryPath = "/v1/inquiry";
    private const long AmountRial = 1_234_570;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Start_posts_the_exact_rial_request_and_builds_the_redirect()
    {
        using var harness = new GatewayTestHarness("zibal", "https://zibal.example.test");
        var gateway = harness.Create<ZibalGateway>();
        var id = Ids.New();
        var callback = new Uri("https://api.example.test/v1/payments/callback/zibal");
        harness.Stub.Script(RequestPath, """{"result":100,"trackId":4180275319}""");

        var started = await gateway.StartAsync(new(id, AmountRial, callback, "09120000000"), Ct);

        started.IsSuccess.ShouldBeTrue();
        started.Value.ProviderRef.ShouldBe(TrackId);
        started.Value.RedirectUrl.AbsoluteUri.ShouldBe("https://zibal.example.test/start/4180275319");
        harness.AssertPost(RequestPath, $$"""
            {"merchant":"{{harness.Merchant}}","amount":1234570,"callbackUrl":"{{callback}}","orderId":"{{id}}","mobile":"09120000000"}
            """);
    }

    [Fact]
    public void The_credential_fingerprint_follows_the_credential_and_endpoint_and_reveals_neither()
    {
        using var first = new GatewayTestHarness("zibal", "https://zibal.example.test");
        using var second = new GatewayTestHarness("zibal", "https://zibal.example.test");
        var fingerprint = first.Create<ZibalGateway>().CredentialFingerprint;

        fingerprint.ShouldNotBeNull().Length.ShouldBe(64);
        fingerprint.ShouldNotContain(first.Merchant);
        first.Create<ZibalGateway>().CredentialFingerprint.ShouldBe(fingerprint);
        second.Create<ZibalGateway>().CredentialFingerprint.ShouldNotBe(fingerprint);
        first.Create<ZarinpalGateway>().CredentialFingerprint.ShouldNotBe(fingerprint);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(201)]
    public async Task Verify_posts_merchant_and_numeric_track_id_and_recognizes_paid_codes(int code)
    {
        using var harness = new GatewayTestHarness("zibal", "https://zibal.example.test");
        var gateway = harness.Create<ZibalGateway>();
        harness.Stub.Script(VerifyPath, $$"""
            {"result":{{code}},"amount":1234570,"refNumber":"test-ref","cardNumber":"123456******7890"}
            """);

        var verified = await gateway.VerifyAsync(new(TrackId, AmountRial), Ct);

        verified.IsSuccess.ShouldBeTrue();
        verified.Value.ShouldBe(new GatewayVerification(true, AmountRial, "test-ref", "123456******7890"));
        harness.AssertPost(VerifyPath, $$"""{"merchant":"{{harness.Merchant}}","trackId":4180275319}""");
    }

    [Fact]
    public async Task Verify_decline_is_unpaid_and_logs_exclude_merchant_and_full_track_id()
    {
        using var harness = new GatewayTestHarness("zibal", "https://zibal.example.test");
        var gateway = harness.Create<ZibalGateway>();
        harness.Stub.Script(VerifyPath, $$"""
            {"result":202,"message":"{{harness.Merchant}} {{TrackId}}"}
            """);

        var verified = await gateway.VerifyAsync(new(TrackId, AmountRial), Ct);

        verified.IsSuccess.ShouldBeTrue();
        verified.Value.Paid.ShouldBeFalse();
        harness.Stub.Calls.ShouldHaveSingleItem();
        harness.Logs.AssertRedacted(harness.Merchant, TrackId);
    }

    [Theory]
    [InlineData(1, GatewayPaymentState.Verified)]
    [InlineData(2, GatewayPaymentState.PaidUnverified)]
    [InlineData(3, GatewayPaymentState.Failed)]
    [InlineData(-1, GatewayPaymentState.Pending)]
    [InlineData(99, GatewayPaymentState.Unknown)]
    public async Task Inquiry_posts_merchant_and_track_id_and_reads_state_and_rial_amount(int status, GatewayPaymentState state)
    {
        using var harness = new GatewayTestHarness("zibal", "https://zibal.example.test");
        var gateway = harness.Create<ZibalGateway>();
        harness.Stub.Script(InquiryPath, $$"""{"result":100,"status":{{status}},"amount":1234560}""");

        var inquiry = await gateway.InquireAsync(TrackId, AmountRial, Ct);

        inquiry.IsSuccess.ShouldBeTrue();
        inquiry.Value.ShouldBe(new GatewayInquiry(state, 1_234_560));
        harness.AssertPost(InquiryPath, $$"""{"merchant":"{{harness.Merchant}}","trackId":4180275319}""");
    }

    [Fact]
    public async Task Inquiry_with_an_internal_error_returns_gateway_error()
    {
        using var harness = new GatewayTestHarness("zibal", "https://zibal.example.test");
        var gateway = harness.Create<ZibalGateway>();
        harness.Stub.Script(InquiryPath, """{"result":100,"status":-2}""");

        var inquiry = await gateway.InquireAsync(TrackId, AmountRial, Ct);

        inquiry.IsFailure.ShouldBeTrue();
        inquiry.Error.Code.ShouldBe("GATEWAY_ERROR");
    }

    [Fact]
    public async Task Verify_timeout_returns_gateway_error_without_retry()
    {
        using var harness = new GatewayTestHarness("zibal", "https://zibal.example.test", TimeSpan.FromMilliseconds(100));
        var gateway = harness.Create<ZibalGateway>();
        harness.Stub.Script(VerifyPath, """{"result":100,"amount":1234570}""", delay: TimeSpan.FromSeconds(2));

        var verified = await gateway.VerifyAsync(new(TrackId, AmountRial), Ct);

        verified.IsSuccess.ShouldBeFalse();
        verified.Error.Code.ShouldBe("GATEWAY_ERROR");
        harness.Stub.Calls.ShouldHaveSingleItem();
        harness.Logs.AssertRedacted(harness.Merchant, TrackId);
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("0", false)]
    public void Callback_reads_track_id_and_reported_success(string success, bool reportedSuccess)
    {
        using var harness = new GatewayTestHarness("zibal", "https://zibal.example.test");
        var gateway = harness.Create<ZibalGateway>();
        var query = new Dictionary<string, string>
        {
            ["trackId"] = TrackId,
            ["success"] = success,
            ["orderId"] = Ids.New().ToString(),
            ["status"] = "2",
        };

        gateway.ParseCallback(query).ShouldBe(new GatewayCallback(TrackId, reportedSuccess));
        query.Remove("trackId");
        gateway.ParseCallback(query).ShouldBeNull();
    }
}

internal sealed class GatewayTestHarness : IDisposable
{
    private readonly HttpClient _client;
    private readonly ServiceProvider _services;

    public GatewayTestHarness(string kind, string baseUrl, TimeSpan? timeout = null)
    {
        _client = new HttpClient(Stub) { BaseAddress = new Uri(baseUrl), Timeout = timeout ?? TimeSpan.FromSeconds(10) };
        var clients = Substitute.For<IHttpClientFactory>();
        clients.CreateClient($"payments-{kind}").Returns(_client);

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Payments:Gateways:Zibal:Merchant"] = Merchant,
            ["Payments:Gateways:Zibal:BaseUrl"] = baseUrl,
            ["Payments:Gateways:Zarinpal:MerchantId"] = Merchant,
            ["Payments:Gateways:Zarinpal:BaseUrl"] = baseUrl,
        }).Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddOptions<PaymentsOptions>().Bind(configuration.GetSection("Payments"));
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<PaymentsOptions>>().Value);
        services.AddSingleton(clients);
        services.AddSingleton(_client);
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(Logs));
        _services = services.BuildServiceProvider();
    }

    public string Merchant { get; } = $"synthetic-merchant-{Ids.New():N}";
    public StubGatewayHandler Stub { get; } = new();
    public FakeLogCollector Logs { get; } = new();

    public T Create<T>() where T : IPaymentGateway => ActivatorUtilities.CreateInstance<T>(_services);

    public void AssertPost(string path, string json)
    {
        var call = Stub.Calls.ShouldHaveSingleItem();
        call.Method.ShouldBe(HttpMethod.Post);
        call.Path.ShouldBe(path);
        using var actual = JsonDocument.Parse(call.Body);
        using var expected = JsonDocument.Parse(json);
        JsonElement.DeepEquals(actual.RootElement, expected.RootElement).ShouldBeTrue($"Unexpected request sent to {path}");
    }

    public void Dispose()
    {
        _services.Dispose();
        _client.Dispose();
    }

    internal sealed class FakeLogCollector : ILoggerProvider, ILogger
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> _entries = new();

        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            _entries.Enqueue($"{formatter(state, exception)} {state} {exception}");
            if (state is IEnumerable<KeyValuePair<string, object?>> properties)
                _entries.Enqueue(string.Join(" ", properties.Select(property => property.Value)));
        }

        public void AssertRedacted(string merchant, string providerRef)
        {
            var logs = string.Join("\n", _entries);
            logs.ShouldNotContain(merchant);
            logs.ShouldNotContain(providerRef);
        }

        public void Dispose() { }
    }
}
