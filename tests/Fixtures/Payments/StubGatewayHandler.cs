using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace Dokoon.Tests.Fixtures.Payments;

public sealed record StubGatewayCall(HttpMethod Method, string Path, string? Body);

public sealed class StubGatewayHandler : HttpMessageHandler
{
    private readonly ConcurrentDictionary<string, ConcurrentQueue<(HttpStatusCode Status, string Json)>> _responses =
        new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<StubGatewayCall> _calls = new();

    public IReadOnlyList<StubGatewayCall> Calls => _calls.ToArray();

    public void Enqueue(string path, string json, HttpStatusCode status = HttpStatusCode.OK)
        => _responses.GetOrAdd(path, static _ => new()).Enqueue((status, json));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var path = request.RequestUri?.AbsolutePath ?? throw new InvalidOperationException("The stub requires an absolute URI.");
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        _calls.Enqueue(new StubGatewayCall(request.Method, path, body));

        if (!_responses.TryGetValue(path, out var queue) || !queue.TryDequeue(out var response))
            throw new InvalidOperationException($"No scripted gateway response remains for {path}.");

        return new HttpResponseMessage(response.Status)
        {
            Content = new StringContent(response.Json, Encoding.UTF8, "application/json"),
            RequestMessage = request,
        };
    }
}
