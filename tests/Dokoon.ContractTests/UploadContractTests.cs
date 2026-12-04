using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;

namespace Dokoon.ContractTests;

/// <summary>E3 T6 (B-18 follow-up): POST /uploads answers exactly the contract's inline {id, url}.</summary>
public sealed class UploadContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // A valid 1x1 PNG.
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    [Fact]
    public async Task Upload_response_has_exactly_id_and_url()
    {
        var c = await fx.SignedInAsync();
        var file = new ByteArrayContent(Png);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");

        var res = await c.PostAsync("/v1/uploads", new MultipartFormDataContent { { file, "file", "a.png" } }, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = JsonNode.Parse(await res.Content.ReadAsStringAsync(Ct))!.AsObject();
        body.Select(p => p.Key).Order().ShouldBe(["id", "url"]);
        body.All(p => p.Value is JsonValue v && v.TryGetValue<string>(out _)).ShouldBeTrue();
        Guid.TryParse(body["id"]!.GetValue<string>(), out _).ShouldBeTrue();
        Uri.TryCreate(body["url"]!.GetValue<string>(), UriKind.Absolute, out _).ShouldBeTrue();
    }
}
