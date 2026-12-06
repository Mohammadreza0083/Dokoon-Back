using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Domain;
using Dokoon.Modules.Media.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dokoon.Modules.Media.IntegrationTests;

/// <summary>E3 T6: bucket at start-up, listing and deleting, and the orphan cleanup on real SeaweedFS.</summary>
public sealed class StorageMaintenanceTests(SeaweedFixture s3) : IClassFixture<SeaweedFixture>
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

    private static string NewBucket() => "m-" + Guid.NewGuid().ToString("N")[..10];

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>Only the keys it is given exist as upload rows.</summary>
    private sealed class KnownKeys(params string[] keys) : IUploadRepository
    {
        public Task AddAsync(Upload upload, CancellationToken ct) => Task.CompletedTask;
        public Task<Upload?> GetOwnedAsync(Guid uploadId, Guid ownerId, CancellationToken ct) => Task.FromResult<Upload?>(null);
        public Task<IReadOnlySet<string>> ExistingKeysAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct)
            => Task.FromResult<IReadOnlySet<string>>(storageKeys.Where(keys.Contains).ToHashSet());
    }

    [Fact]
    public async Task The_bucket_is_created_at_start_up_before_any_upload()
    {
        var storage = Storage(NewBucket());

        await new StorageBucketInitializer(storage, NullLogger<StorageBucketInitializer>.Instance).InitializeAsync(Ct);

        (await storage.ListAsync("uploads/", Ct).ToListAsync(Ct)).ShouldBeEmpty(); // a missing bucket would throw
    }

    [Fact]
    public async Task Listing_pages_through_every_object_and_delete_removes_one()
    {
        var storage = Storage(NewBucket());
        var keys = Enumerable.Range(0, 3).Select(i => $"uploads/2026/12/{i}-{Guid.NewGuid():N}.png").ToList();
        foreach (var key in keys) await storage.PutAsync(key, [1, 2, 3], "image/png", Ct);
        await storage.PutAsync("other/x.png", [1], "image/png", Ct);

        var listed = await storage.ListAsync("uploads/", Ct).ToListAsync(Ct);
        listed.Select(o => o.Key).ShouldBe(keys, ignoreOrder: true);
        listed.ShouldAllBe(o => o.LastModified > DateTimeOffset.UtcNow.AddMinutes(-5));

        await storage.DeleteAsync(keys[0], Ct);
        await storage.DeleteAsync("uploads/never-existed.png", Ct);
        (await storage.ListAsync("uploads/", Ct).ToListAsync(Ct)).Select(o => o.Key).ShouldBe(keys.Skip(1), ignoreOrder: true);
    }

    [Fact]
    public async Task Orphan_cleanup_deletes_only_old_objects_without_a_row()
    {
        var storage = Storage(NewBucket());
        var kept = $"uploads/2026/12/{Guid.NewGuid():N}.jpg";
        var orphan = $"uploads/2026/12/{Guid.NewGuid():N}.jpg";
        await storage.PutAsync(kept, [1], "image/jpeg", Ct);
        await storage.PutAsync(orphan, [1], "image/jpeg", Ct);
        var services = new ServiceCollection().AddScoped<IUploadRepository>(_ => new KnownKeys(kept)).BuildServiceProvider();

        // Right now both are younger than a day: nothing goes.
        var now = new OrphanObjectCleanup(services.GetRequiredService<IServiceScopeFactory>(), storage, TimeProvider.System, NullLogger<OrphanObjectCleanup>.Instance);
        (await now.RunOnceAsync(Ct)).ShouldBe(0);

        var later = new OrphanObjectCleanup(services.GetRequiredService<IServiceScopeFactory>(), storage,
            new FixedClock(DateTimeOffset.UtcNow + OrphanPolicy.MinAge + TimeSpan.FromHours(1)), NullLogger<OrphanObjectCleanup>.Instance);
        (await later.RunOnceAsync(Ct)).ShouldBe(1);

        (await storage.ListAsync("uploads/", Ct).ToListAsync(Ct)).Select(o => o.Key).ShouldBe([kept]);
    }
}
