using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace Dokoon.Tests.Fixtures;

public sealed record StubGatewayCall(HttpMethod Method, string Path, string Body);

public sealed class StubGatewayHandler : HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<(string Json, TimeSpan? Delay)>> _responses =
        new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<StubGatewayCall> _calls = new();

    public IReadOnlyList<StubGatewayCall> Calls => _calls.ToArray();

    public void Script(string path, string json, TimeSpan? delay = null)
        => _responses.GetOrAdd(path, static _ => new()).Enqueue((json, delay));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var path = request.RequestUri?.AbsolutePath ?? throw new InvalidOperationException("The stub requires an absolute URI.");
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        _calls.Enqueue(new StubGatewayCall(request.Method, path, body));

        if (!_responses.TryGetValue(path, out var queue) || !queue.TryDequeue(out var response))
            throw new InvalidOperationException($"No scripted gateway response remains for {path}.");

        if (response.Delay is { } delay)
            await Task.Delay(delay, cancellationToken);

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(response.Json, Encoding.UTF8, "application/json"),
            RequestMessage = request,
        };
    }
}
