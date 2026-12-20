using System.Net;
using System.Text.Json;
using Dokoon.Modules.Notifications.Application.Abstractions;
using Dokoon.Modules.Notifications.Infrastructure;
using Dokoon.Modules.Notifications.Infrastructure.Push;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Notifications.Tests;

public sealed class FcmPushSenderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly PushMessage Message = new("Order accepted", "Preparing your order", "order",
        Guid.Parse("9faf54cc-101a-4c37-a8a2-e2e29ded8a0a"), Guid.Parse("8205b002-a384-437b-bd60-2f8f9ad52ee1"));

    [Fact]
    public async Task Sends_the_fcm_v1_message_and_reuses_the_oauth_token()
    {
        using var handler = new StubHttpHandler(HttpStatusCode.OK);
        using var client = new HttpClient(handler);
        using var logs = new FakeLogCollector();
        var fetches = 0;
        var oauth = "synthetic-oauth-" + Ids.New().ToString("N");
        var accessToken = new FcmAccessTokenProvider(TimeProvider.System, _ =>
        {
            fetches++;
            return Task.FromResult((oauth, TimeProvider.System.GetUtcNow().AddHours(1)));
        });
        var sender = Create(client, accessToken, logs);
        var device = "synthetic-device-" + Ids.New().ToString("N");

        (await sender.SendAsync(device, Message, Ct)).ShouldBe(PushOutcome.Sent);
        (await sender.SendAsync(device, Message, Ct)).ShouldBe(PushOutcome.Sent);

        fetches.ShouldBe(1);
        handler.Calls.Count.ShouldBe(2);
        var call = handler.Calls[0];
        call.Method.ShouldBe(HttpMethod.Post);
        call.Uri.AbsoluteUri.ShouldBe("https://fcm.googleapis.com/v1/projects/test-project/messages:send");
        call.Authorization.ShouldBe("Bearer " + oauth);
        using var actual = JsonDocument.Parse(call.Body);
        using var expected = JsonDocument.Parse($$$$"""
            {"message":{"token":"{{{{device}}}}","notification":{"title":"Order accepted","body":"Preparing your order"},
            "data":{"notificationId":"{{{{Message.NotificationId}}}}","screen":"order","id":"{{{{Message.TargetId}}}}"},
            "android":{"priority":"high"}}}
            """);
        JsonElement.DeepEquals(actual.RootElement, expected.RootElement).ShouldBeTrue();
        logs.AssertRedacted(device);
        logs.AssertRedacted(oauth);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, PushOutcome.TokenGone)]
    [InlineData(HttpStatusCode.ServiceUnavailable, PushOutcome.TransientFailure)]
    [InlineData(HttpStatusCode.TooManyRequests, PushOutcome.TransientFailure)]
    public async Task Classifies_provider_failures_and_redacts_the_response(HttpStatusCode status, PushOutcome expected)
    {
        var device = "synthetic-device-" + Ids.New().ToString("N");
        using var handler = new StubHttpHandler(status, """{"error":{"message":"DEVICE"}}""".Replace("DEVICE", device, StringComparison.Ordinal));
        using var client = new HttpClient(handler);
        using var logs = new FakeLogCollector();
        var oauth = "synthetic-oauth-" + Ids.New().ToString("N");
        var accessToken = new FcmAccessTokenProvider(TimeProvider.System,
            _ => Task.FromResult((oauth, TimeProvider.System.GetUtcNow().AddHours(1))));
        var sender = Create(client, accessToken, logs);

        (await sender.SendAsync(device, Message, Ct)).ShouldBe(expected);

        handler.Calls.ShouldHaveSingleItem();
        logs.AssertRedacted(device);
        logs.AssertRedacted(oauth);
    }

    [Theory]
    [InlineData("""{"error":{"details":[null,{"@type":"type.googleapis.com/google.firebase.fcm.v1.FcmError","errorCode":"UNREGISTERED"}]}}""", PushOutcome.TokenGone)]
    [InlineData("""{"error":{"details":[{"@type":"type.googleapis.com/google.firebase.fcm.v1.FcmError","errorCode":"INVALID_ARGUMENT"}]}}""", PushOutcome.TokenGone)]
    [InlineData("""{"error":{"status":"INVALID_ARGUMENT","details":[{"@type":"type.googleapis.com/google.rpc.BadRequest"}]}}""", PushOutcome.TransientFailure)]
    public async Task Only_removes_tokens_when_fcm_identifies_a_token_error(string body, PushOutcome expected)
    {
        using var handler = new StubHttpHandler(HttpStatusCode.BadRequest, body);
        using var client = new HttpClient(handler);
        using var logs = new FakeLogCollector();
        using var accessToken = new FcmAccessTokenProvider(TimeProvider.System,
            _ => Task.FromResult(("synthetic-oauth", TimeProvider.System.GetUtcNow().AddHours(1))));
        var sender = Create(client, accessToken, logs);

        (await sender.SendAsync("synthetic-device", Message, Ct)).ShouldBe(expected);
    }

    [Fact]
    public async Task Treats_an_io_failure_while_reading_an_error_response_as_transient()
    {
        using var content = new StreamContent(new FailingResponseStream());
        using var handler = new StubHttpHandler(HttpStatusCode.BadRequest, responseContent: content);
        using var client = new HttpClient(handler);
        using var logs = new FakeLogCollector();
        using var accessToken = new FcmAccessTokenProvider(TimeProvider.System,
            _ => Task.FromResult(("synthetic-oauth", TimeProvider.System.GetUtcNow().AddHours(1))));
        var sender = Create(client, accessToken, logs);

        (await sender.SendAsync("synthetic-device", Message, Ct)).ShouldBe(PushOutcome.TransientFailure);
        logs.AssertRedacted("synthetic-response");
    }

    private sealed class FailingResponseStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => ValueTask.FromException<int>(new IOException("synthetic-response"));
    }

    private static FcmPushSender Create(HttpClient client, FcmAccessTokenProvider accessTokens, FakeLogCollector logs) =>
        new(client, Options.Create(new NotificationsOptions
        {
            Fcm = new() { ProjectId = "test-project" },
        }), accessTokens, logs.CreateLogger<FcmPushSender>());
}

internal sealed class StubHttpHandler(HttpStatusCode status, string? responseBody = null, HttpContent? responseContent = null) : HttpMessageHandler
{
    public List<HttpCall> Calls { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is { } content ? await content.ReadAsByteArrayAsync(ct) : [];
        Calls.Add(new HttpCall(request.Method, request.RequestUri!, request.Headers.Authorization?.ToString(),
            request.Headers.ToDictionary(header => header.Key, header => string.Join(",", header.Value),
                StringComparer.OrdinalIgnoreCase), request.Content?.Headers.ContentEncoding.SingleOrDefault(), body));

        var response = new HttpResponseMessage(status);
        if (responseContent is not null)
        {
            response.Content = responseContent;
        }
        else if (responseBody is not null)
        {
            response.Content = new StringContent(responseBody, System.Text.Encoding.UTF8, "application/json");
        }

        return response;
    }

    internal sealed record HttpCall(HttpMethod Method, Uri Uri, string? Authorization,
        IReadOnlyDictionary<string, string> Headers, string? ContentEncoding, byte[] Body);
}

internal sealed class FakeLogCollector : ILoggerProvider, ILogger
{
    private readonly List<string> _entries = [];
    private readonly ILoggerFactory _factory;

    public FakeLogCollector() => _factory = LoggerFactory.Create(builder =>
        builder.SetMinimumLevel(LogLevel.Trace).AddProvider(this));

    public ILogger<T> CreateLogger<T>() => _factory.CreateLogger<T>();
    public ILogger CreateLogger(string categoryName) => this;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        _entries.Add($"{formatter(state, exception)} {state} {exception}");
        if (state is IEnumerable<KeyValuePair<string, object?>> properties)
        {
            _entries.AddRange(properties.Select(property => $"{property.Key}={property.Value}"));
        }
    }

    public void AssertRedacted(string value) => string.Join("\n", _entries).ShouldNotContain(value);
    public void Dispose() => _factory.Dispose();
}
