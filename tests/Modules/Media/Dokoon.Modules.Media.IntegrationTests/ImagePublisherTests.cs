using System.Net;
using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Media.Domain;
using Dokoon.Modules.Media.Infrastructure;
using Dokoon.Modules.Media.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;

namespace Dokoon.Modules.Media.IntegrationTests;

/// <summary>E4 T6 (B-26, L5): public WebP sizes of an approved photo, in real SeaweedFS.</summary>
[Collection(nameof(PostgresCollection))]
public sealed class ImagePublisherTests(PostgresFixture db, SeaweedFixture s3) : IClassFixture<SeaweedFixture>, IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly S3ObjectStorage _storage = new(new MediaStorageOptions
    {
        Endpoint = s3.Endpoint,
        PublicEndpoint = s3.Endpoint,
        AccessKey = SeaweedFixture.AccessKey,
        SecretKey = SeaweedFixture.SecretKey,
        Bucket = "publish-test",
    });

    public async ValueTask InitializeAsync()
    {
        await using var owner = MediaDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct);
    }

    public ValueTask DisposeAsync()
    {
        _storage.Dispose();
        return ValueTask.CompletedTask;
    }

    private static byte[] Fixture(string name)
        => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    /// <summary>Stores the bytes as a private upload of <paramref name="owner"/>, like POST /uploads does.</summary>
    private async Task<Upload> StoredAsync(Guid owner, string fixture, ImageFormat format)
    {
        var bytes = Fixture(fixture);
        using var image = SKBitmap.Decode(bytes);
        var upload = Upload.Create(owner, format, bytes.Length, image.Width, image.Height, DateTimeOffset.UtcNow);
        await _storage.PutAsync(upload.StorageKey, bytes, format.ContentType(), Ct);
        await using var context = MediaDbContext.Create(db.App);
        await new UploadRepository(context, _storage).AddAsync(upload, Ct);
        return upload;
    }

    private async Task<PublishedImage?> PublishAsync(Guid uploadId, Guid owner)
    {
        await using var context = MediaDbContext.Create(db.App);
        return await new ImagePublisher(context, _storage).PublishAsync(uploadId, owner, Ct);
    }

    private async Task<SKBitmap> FetchWebpAsync(Uri url)
    {
        url.Query.ShouldBeEmpty();
        url.AbsolutePath.ShouldContain("/public/");
        var key = url.AbsolutePath[(url.AbsolutePath.IndexOf("/public/", StringComparison.Ordinal) + 1)..];
        var bytes = (await _storage.GetAsync(key, Ct)).ShouldNotBeNull();
        bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8).ShouldBeTrue();
        bytes.AsSpan().IndexOf("Exif"u8).ShouldBe(-1);
        return SKBitmap.Decode(bytes);
    }

    [Fact]
    public async Task A_large_photo_is_published_in_three_webp_sizes()
    {
        var owner = Guid.CreateVersion7();
        var upload = await StoredAsync(owner, "wide.jpg", ImageFormat.Jpeg);

        var published = (await PublishAsync(upload.Id, owner)).ShouldNotBeNull();

        var sizes = new[] { published.Small, published.Medium, published.Large };
        sizes.Distinct().Count().ShouldBe(3);
        for (var i = 0; i < 3; i++)
        {
            using var image = await FetchWebpAsync(sizes[i]);
            Math.Max(image.Width, image.Height).ShouldBeLessThanOrEqualTo(IImagePublisher.Edges[i]);
        }
    }

    [Fact]
    public async Task A_small_photo_is_never_upscaled()
    {
        var owner = Guid.CreateVersion7();
        var upload = await StoredAsync(owner, "small.png", ImageFormat.Png);
        using var original = SKBitmap.Decode(Fixture("small.png"));

        var published = (await PublishAsync(upload.Id, owner)).ShouldNotBeNull();

        using var large = await FetchWebpAsync(published.Large);
        (large.Width, large.Height).ShouldBe((original.Width, original.Height));
    }

    [Fact]
    public async Task The_public_key_is_not_the_private_key_and_is_unguessable()
    {
        var owner = Guid.CreateVersion7();
        var upload = await StoredAsync(owner, "small.png", ImageFormat.Png);

        var published = (await PublishAsync(upload.Id, owner)).ShouldNotBeNull();

        published.Medium.AbsolutePath.ShouldNotContain(upload.StorageKey);
        published.Medium.AbsolutePath.ShouldNotContain(owner.ToString());
        published.Medium.AbsolutePath.ShouldNotContain(owner.ToString("N"));
    }

    [Fact]
    public async Task Publishing_again_gives_the_same_urls()
    {
        var owner = Guid.CreateVersion7();
        var upload = await StoredAsync(owner, "small.png", ImageFormat.Png);

        var first = await PublishAsync(upload.Id, owner);
        var second = await PublishAsync(upload.Id, owner);

        second.ShouldBe(first);
    }

    [Fact]
    public async Task Someone_elses_or_an_unknown_upload_is_null()
    {
        var owner = Guid.CreateVersion7();
        var upload = await StoredAsync(owner, "small.png", ImageFormat.Png);

        (await PublishAsync(upload.Id, Guid.CreateVersion7())).ShouldBeNull();
        (await PublishAsync(Guid.CreateVersion7(), owner)).ShouldBeNull();
    }

    [Fact]
    public async Task Public_urls_use_the_public_endpoint_without_a_signature()
    {
        var owner = Guid.CreateVersion7();
        var upload = await StoredAsync(owner, "small.webp", ImageFormat.Webp);

        var published = (await PublishAsync(upload.Id, owner)).ShouldNotBeNull();

        published.Medium.GetLeftPart(UriPartial.Authority).ShouldBe(new Uri(s3.Endpoint).GetLeftPart(UriPartial.Authority));
        published.Medium.Query.ShouldBeEmpty();
        _storage.PublicUrl("public/x/640.webp").ShouldBe(new Uri(new Uri(s3.Endpoint), "/publish-test/public/x/640.webp"));
    }

    [Fact]
    public async Task Get_returns_null_for_a_missing_object()
        => (await _storage.GetAsync("public/missing/" + Guid.CreateVersion7() + ".webp", Ct)).ShouldBeNull();

    [Fact]
    public async Task Unsigned_reads_of_private_keys_stay_forbidden()
    {
        var url = _storage.PublicUrl("uploads/2026/12/x.png");

        using var http = new HttpClient();
        (await http.GetAsync(url, Ct)).StatusCode.ShouldBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
    }
}
