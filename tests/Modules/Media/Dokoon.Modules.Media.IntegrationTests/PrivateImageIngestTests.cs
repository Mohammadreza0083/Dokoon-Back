using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Media.Infrastructure;
using Dokoon.Modules.Media.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Media.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class PrivateImageIngestTests(PostgresFixture db, SeaweedFixture s3) : IClassFixture<SeaweedFixture>, IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ServiceProvider _services = null!;

    public async ValueTask InitializeAsync()
    {
        await using var owner = MediaDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct);

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = db.App,
            ["Storage:Endpoint"] = s3.Endpoint,
            ["Storage:PublicEndpoint"] = s3.Endpoint,
            ["Storage:AccessKey"] = SeaweedFixture.AccessKey,
            ["Storage:SecretKey"] = SeaweedFixture.SecretKey,
            ["Storage:Bucket"] = "ingest-test",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddMediaInfrastructure(configuration);
        _services = services.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null) await _services.DisposeAsync();
    }

    [Fact]
    public async Task A_valid_image_creates_an_upload_visible_only_to_its_owner()
    {
        await using var scope = _services.CreateAsyncScope();
        var ingest = scope.ServiceProvider.GetRequiredService<IPrivateImageIngest>();
        await using var image = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "small.png"));
        var owner = Ids.New();

        var result = await ingest.IngestAsync(image, image.Length, owner, Ct);

        result.IsSuccess.ShouldBeTrue();
        var uploads = scope.ServiceProvider.GetRequiredService<IUploadQuery>();
        (await uploads.GetOwnedAsync(result.Value, owner, Ct)).ShouldNotBeNull();
        (await uploads.GetOwnedAsync(result.Value, Ids.New(), Ct)).ShouldBeNull();
    }

    [Theory]
    [InlineData(64, "UPLOAD_TYPE_NOT_ALLOWED")]
    [InlineData(5 * 1024 * 1024 + 1, "UPLOAD_TOO_LARGE")]
    public async Task Invalid_uploads_use_the_existing_error_codes(int length, string code)
    {
        await using var scope = _services.CreateAsyncScope();
        var ingest = scope.ServiceProvider.GetRequiredService<IPrivateImageIngest>();
        using var content = new MemoryStream(new byte[length]);

        var result = await ingest.IngestAsync(content, length, Ids.New(), Ct);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(code);
    }
}
