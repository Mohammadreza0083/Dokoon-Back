using System.Net;
using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Media.Domain;
using Dokoon.Modules.Media.Infrastructure;
using Dokoon.Modules.Media.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Media.IntegrationTests;

/// <summary>Real SeaweedFS (S3 with credentials) and the signed GET URLs clients receive.</summary>
public sealed class S3ObjectStorageTests(SeaweedFixture s3) : IClassFixture<SeaweedFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private S3ObjectStorage Storage(string bucket) => new(new MediaStorageOptions
    {
        Endpoint = s3.Endpoint,
        PublicEndpoint = s3.Endpoint,
        AccessKey = SeaweedFixture.AccessKey,
        SecretKey = SeaweedFixture.SecretKey,
        Bucket = bucket,
    });

    [Fact]
    public async Task A_stored_object_is_readable_through_its_signed_url_only()
    {
        var storage = Storage("test-" + Guid.NewGuid().ToString("N")[..8]); // a new bucket: created on first put
        var key = $"uploads/2026/12/{Guid.CreateVersion7()}.png";
        byte[] content = [137, 80, 78, 71, 1, 2, 3];

        await storage.PutAsync(key, content, "image/png", Ct);
        var signed = storage.SignedGetUrl(key, TimeSpan.FromMinutes(10));

        using var http = new HttpClient();
        var res = await http.GetAsync(signed, Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await res.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(content);
        res.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");

        var unsigned = new UriBuilder(signed) { Query = string.Empty }.Uri;
        (await http.GetAsync(unsigned, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public void The_signed_url_uses_the_public_endpoint_and_expires()
    {
        var storage = new S3ObjectStorage(new MediaStorageOptions
        {
            Endpoint = s3.Endpoint,
            PublicEndpoint = "https://media.loghmechiapp.ir",
            AccessKey = SeaweedFixture.AccessKey,
            SecretKey = SeaweedFixture.SecretKey,
            Bucket = "dokoon",
        });

        var url = storage.SignedGetUrl("uploads/2026/12/a.png", TimeSpan.FromMinutes(10));

        url.GetLeftPart(UriPartial.Authority).ShouldBe("https://media.loghmechiapp.ir");
        url.Query.ShouldContain("X-Amz-Expires=600");
    }
}

[Collection(nameof(PostgresCollection))]
public sealed class UploadPersistenceTests(PostgresFixture db) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Signing is local computation: no storage server is contacted by these tests.
    private static readonly S3ObjectStorage Offline = new(new MediaStorageOptions
    {
        Endpoint = "http://storage.invalid:8333",
        PublicEndpoint = "https://media.loghmechiapp.ir",
        AccessKey = "offline",
        SecretKey = Guid.NewGuid().ToString("N"),
        Bucket = "dokoon",
    });

    public async ValueTask InitializeAsync()
    {
        await using var owner = MediaDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task An_upload_is_found_only_for_its_owner()
    {
        var owner = Guid.CreateVersion7();
        var upload = Upload.Create(owner, ImageFormat.Jpeg, 2048, 64, 48, DateTimeOffset.UtcNow);
        await using (var context = MediaDbContext.Create(db.App))
        {
            await new UploadRepository(context, Offline).AddAsync(upload, Ct); // saves: the command has no unit of work
        }

        await using var read = MediaDbContext.Create(db.App);
        IUploadQuery query = new UploadRepository(read, Offline);
        var mine = await query.GetOwnedAsync(upload.Id, owner, Ct);
        mine.ShouldNotBeNull();
        mine.StorageKey.ShouldBe(upload.StorageKey);
        mine.ContentType.ShouldBe("image/jpeg");

        (await query.GetOwnedAsync(upload.Id, Guid.CreateVersion7(), Ct)).ShouldBeNull(); // someone else's id
        (await query.GetOwnedAsync(Guid.CreateVersion7(), owner, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Other_modules_get_a_signed_url_only_for_the_owners_upload()
    {
        var owner = Guid.CreateVersion7();
        var upload = Upload.Create(owner, ImageFormat.Png, 2048, 64, 48, DateTimeOffset.UtcNow);
        await using (var context = MediaDbContext.Create(db.App))
        {
            await new UploadRepository(context, Offline).AddAsync(upload, Ct);
        }

        await using var read = MediaDbContext.Create(db.App);
        IUploadQuery query = new UploadRepository(read, Offline);
        var url = await query.SignedUrlAsync(upload.Id, owner, Ct);

        url.ShouldNotBeNull();
        url.GetLeftPart(UriPartial.Authority).ShouldBe("https://media.loghmechiapp.ir");
        url.AbsolutePath.ShouldEndWith(upload.StorageKey);
        url.Query.ShouldContain("X-Amz-Expires=600");
        (await query.SignedUrlAsync(upload.Id, Guid.CreateVersion7(), Ct)).ShouldBeNull();
        (await query.SignedUrlAsync(Guid.CreateVersion7(), owner, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Existing_keys_are_only_those_with_an_upload_row()
    {
        var upload = Upload.Create(Guid.CreateVersion7(), ImageFormat.Jpeg, 2048, 64, 48, DateTimeOffset.UtcNow);
        await using (var context = MediaDbContext.Create(db.App))
        {
            await new UploadRepository(context, Offline).AddAsync(upload, Ct);
        }

        await using var read = MediaDbContext.Create(db.App);
        var existing = await new UploadRepository(read, Offline).ExistingKeysAsync([upload.StorageKey, "uploads/2026/12/orphan.jpg"], Ct);

        existing.ShouldBe([upload.StorageKey]);
    }
}
