using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Testcontainers.Redis;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

public sealed class StreamTicketStoreTests : IAsyncLifetime
{
    private readonly RedisContainer _redis = new RedisBuilder("redis:7.4-alpine").Build();
    private ServiceProvider _services = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Restaurant = "restaurant";
    private const string Courier = "courier";

    public async ValueTask InitializeAsync()
    {
        await _redis.StartAsync(Ct);
        var services = new ServiceCollection();
        var configuration = Substitute.For<IConfiguration>();
        configuration["Redis:ConnectionString"].Returns(_redis.GetConnectionString());
        services.AddSingleton(configuration);
        services.AddDokoonRealtime();
        services.AddSingleton<IStreamTicketStore, StreamTicketStore>();
        _services = services.BuildServiceProvider();
    }

    [Fact]
    public async Task Restaurant_ticket_cannot_be_claimed_by_courier_audience()
    {
        var store = _services.GetRequiredService<IStreamTicketStore>();
        var user = Ids.New();
        var restaurant = Ids.New();
        var ticket = await store.IssueAsync(Restaurant, user, restaurant, TimeSpan.FromSeconds(30), Ct);

        (await store.ClaimAsync(Courier, ticket, Ct)).ShouldBeNull();
        (await store.ClaimAsync(Restaurant, ticket, Ct)).ShouldBe(new StreamTicketClaim(user, restaurant));
    }

    [Fact]
    public async Task A_ticket_can_only_be_claimed_once()
    {
        var store = _services.GetRequiredService<IStreamTicketStore>();
        var user = Ids.New();
        var restaurant = Ids.New();
        var ticket = await store.IssueAsync(Restaurant, user, restaurant, TimeSpan.FromSeconds(30), Ct);

        (await store.ClaimAsync(Restaurant, ticket, Ct)).ShouldBe(new StreamTicketClaim(user, restaurant));
        (await store.ClaimAsync(Restaurant, ticket, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task An_expired_ticket_cannot_be_claimed()
    {
        var store = _services.GetRequiredService<IStreamTicketStore>();
        var ticket = await store.IssueAsync(Restaurant, Ids.New(), Ids.New(), TimeSpan.FromMilliseconds(200), Ct);
        await Task.Delay(TimeSpan.FromMilliseconds(400), Ct);

        (await store.ClaimAsync(Restaurant, ticket, Ct)).ShouldBeNull();
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null) await _services.DisposeAsync();
        await _redis.DisposeAsync();
    }
}
