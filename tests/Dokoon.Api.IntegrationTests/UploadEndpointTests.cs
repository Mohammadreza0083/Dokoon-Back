using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Dokoon.Api.IntegrationTests;

/// <summary>B-18: POST /uploads over HTTP, stored in real SeaweedFS.</summary>
public sealed class UploadEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static byte[] Fixture(string name)
        => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "MediaFixtures", name));

    private static MultipartFormDataContent Form(byte[] bytes, string fileName, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { file, "file", fileName } };
    }

    [Fact]
    public async Task Uploading_needs_a_signed_in_caller()
        => (await fx.Api.Client().PostAsync("/v1/uploads", Form(Fixture("small.png"), "a.png", "image/png"), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

    [Fact]
    public async Task A_photo_is_stored_without_exif_and_served_through_a_signed_url()
    {
        var c = await fx.SignedInAsync();

        var res = await c.PostAsync("/v1/uploads", Form(Fixture("photo-with-gps.jpg"), "../../etc/passwd.jpg", "image/jpeg"), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Guid.TryParse(body.GetProperty("id").GetString(), out _).ShouldBeTrue();
        var url = new Uri(body.GetProperty("url").GetString()!);
        url.AbsolutePath.ShouldNotContain("passwd");

        using var http = new HttpClient();
        var stored = await http.GetByteArrayAsync(url, Ct);
        stored.AsSpan().IndexOf("SyntheticCam"u8).ShouldBe(-1);
        stored.AsSpan().IndexOf("Exif"u8).ShouldBe(-1);
    }

    [Theory]
    [InlineData("small.gif", "a.gif", "image/gif")]
    [InlineData("not-an-image.jpg", "a.jpg", "image/jpeg")]
    public async Task Other_types_are_422_whatever_they_claim(string fixture, string name, string contentType)
    {
        var c = await fx.SignedInAsync();

        var res = await c.PostAsync("/v1/uploads", Form(Fixture(fixture), name, contentType), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("UPLOAD_TYPE_NOT_ALLOWED");
    }

    [Fact]
    public async Task A_file_over_5_mb_is_refused()
    {
        var c = await fx.SignedInAsync();
        var big = new byte[(5 * 1024 * 1024) + 1024];
        Fixture("small.png").CopyTo(big, 0);

        var res = await c.PostAsync("/v1/uploads", Form(big, "big.png", "image/png"), Ct);

        res.StatusCode.ShouldBeOneOf(HttpStatusCode.RequestEntityTooLarge, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task A_body_over_the_request_limit_is_413_with_the_contract_error()
    {
        // E3 T6: larger than the file limit plus the multipart envelope, so the limit (not the validator) answers.
        var c = await fx.SignedInAsync();
        var huge = new byte[8 * 1024 * 1024];
        Fixture("small.png").CopyTo(huge, 0);

        var res = await c.PostAsync("/v1/uploads", Form(huge, "huge.png", "image/png"), Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        res.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        (await res.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("UPLOAD_TOO_LARGE");
    }

    [Fact]
    public async Task A_request_without_a_file_is_refused()
    {
        var c = await fx.SignedInAsync();

        var res = await c.PostAsync("/v1/uploads", new MultipartFormDataContent { { new StringContent("x", Encoding.UTF8), "other" } }, Ct);

        ((int)res.StatusCode).ShouldBeInRange(400, 422);
    }
}
