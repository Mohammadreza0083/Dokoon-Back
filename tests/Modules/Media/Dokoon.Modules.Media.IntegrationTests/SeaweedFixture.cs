using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Dokoon.Modules.Media.IntegrationTests;

/// <summary>SeaweedFS with S3 credentials, like deploy/docker-compose.yml: anonymous access is refused.</summary>
public sealed class SeaweedFixture : IAsyncLifetime
{
    public const string AccessKey = "test-access";
    // Built at run time so no secret-looking literal sits in the repository.
    public static readonly string SecretKey = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
    private const int S3Port = 8333;

    private readonly IContainer _container = new ContainerBuilder("chrislusf/seaweedfs:4.48")
        .WithEntrypoint("sh", "-c")
        .WithCommand(
            "printf '{\"identities\":[{\"name\":\"test\",\"credentials\":[{\"accessKey\":\"" + AccessKey + "\",\"secretKey\":\"" + SecretKey
            + "\"}],\"actions\":[\"Admin\",\"Read\",\"Write\",\"List\",\"Tagging\"]}]}' > /tmp/s3.json && exec weed server -dir=/data -s3 -s3.config=/tmp/s3.json")
        .WithPortBinding(S3Port, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(S3Port).ForPath("/").ForStatusCodeMatching(c => (int)c < 500)))
        .Build();

    /// <summary>http://host:port of the S3 API, reachable from the tests.</summary>
    public string Endpoint => $"http://{_container.Hostname}:{_container.GetMappedPublicPort(S3Port)}";

    public ValueTask InitializeAsync() => new(_container.StartAsync());

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}
