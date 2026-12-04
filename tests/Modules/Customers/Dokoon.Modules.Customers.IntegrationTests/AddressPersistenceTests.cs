using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Customers.Application.Addresses;
using Dokoon.Modules.Customers.Domain.Addresses;
using Dokoon.Modules.Customers.Infrastructure;
using Dokoon.Modules.Customers.Infrastructure.Persistence;
using Dokoon.Modules.Geo.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Customers.IntegrationTests;

/// <summary>E3 T3 (B-20): addresses on real Postgres through the application role.</summary>
[Collection(nameof(PostgresCollection))]
public sealed class AddressPersistenceTests(PostgresFixture db) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid CityId = Ids.New();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class EverywhereServed : IServiceAreaQuery
    {
        public Task<Guid?> CityAtAsync(GeoPoint point, CancellationToken ct) => Task.FromResult<Guid?>(CityId);
    }

    public async ValueTask InitializeAsync()
    {
        await using var owner = CustomersDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static AddressDetails Details(double lat = 35.7, double lng = 51.4)
        => new("Home", "Valiasr St", null, null, GeoPoint.Create(lat, lng).Value, "Sara", PhoneNumber.Create("09121234567").Value);

    private async Task SeedAsync(Guid userId, int count, DateTimeOffset? at = null)
    {
        await using var ctx = CustomersDbContext.Create(db.App);
        for (var i = 0; i < count; i++)
        {
            ctx.Addresses.Add(Address.Create(userId, Details(), CityId, (at ?? Now).AddMinutes(i)));
        }

        await ctx.SaveChangesAsync(Ct);
    }

    private async Task<Dokoon.SharedKernel.Result<AddressDto>> CreateAsync(Guid userId)
    {
        await using var ctx = CustomersDbContext.Create(db.App);
        var unitOfWork = new EfUnitOfWork<CustomersDbContext>(ctx);
        var handler = new CreateAddressCommandHandler(new AddressRepository(ctx), new EverywhereServed(), TimeProvider.System);
        await unitOfWork.BeginAsync(Ct);
        var result = await handler.Handle(
            new CreateAddressCommand(userId, new AddressInput("Home", "Valiasr St", null, null, new LatLngDto(35.7, 51.4), "Sara", "09121234567")), Ct);
        if (result.IsSuccess) { await unitOfWork.CommitAsync(Ct); } else { await unitOfWork.RollbackAsync(Ct); }
        return result;
    }

    [Fact]
    public async Task Latitude_and_longitude_survive_the_round_trip_in_the_right_order()
    {
        var userId = Ids.New();
        await using (var ctx = CustomersDbContext.Create(db.App))
        {
            ctx.Addresses.Add(Address.Create(userId, Details(lat: 35.123456, lng: 51.654321), CityId, Now));
            await ctx.SaveChangesAsync(Ct);
        }

        await using var read = CustomersDbContext.Create(db.App);
        var stored = await read.Addresses.AsNoTracking().SingleAsync(a => a.UserId == userId, Ct);
        stored.Lat.ShouldBe(35.123456);
        stored.Lng.ShouldBe(51.654321);
    }

    [Fact]
    public async Task Twenty_addresses_in_pages_of_five_come_newest_first_without_repeats()
    {
        var userId = Ids.New();
        await SeedAsync(userId, 20);
        await using var ctx = CustomersDbContext.Create(db.App);
        var handler = new ListAddressesQueryHandler(new AddressRepository(ctx), new EverywhereServed());

        var seen = new List<Guid>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var page = (await handler.Handle(new ListAddressesQuery(userId, new PageRequest(cursor, 5)), Ct)).Value;
            seen.AddRange(page.Items.Select(a => a.Id));
            cursor = page.NextCursor;
            pages++;
        }
        while (cursor is not null && pages < 10);

        pages.ShouldBe(4);
        seen.Count.ShouldBe(20);
        seen.Distinct().Count().ShouldBe(20);
        var expected = await ctx.Addresses.AsNoTracking().Where(a => a.UserId == userId)
            .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id).Select(a => a.Id).ToListAsync(Ct);
        seen.ShouldBe(expected);
    }

    [Fact]
    public async Task Two_parallel_creates_at_the_twentieth_address_let_only_one_through()
    {
        var userId = Ids.New();
        await SeedAsync(userId, Address.MaxPerCustomer - 1);

        var results = await Task.WhenAll(CreateAsync(userId), CreateAsync(userId));

        results.Count(r => r.IsSuccess).ShouldBe(1);
        results.Single(r => r.IsFailure).Error.Code.ShouldBe("ADDRESS_LIMIT_REACHED");
        await using var read = CustomersDbContext.Create(db.App);
        (await read.Addresses.CountAsync(a => a.UserId == userId && a.DeletedAt == null, Ct)).ShouldBe(Address.MaxPerCustomer);
    }

    [Fact]
    public async Task A_deleted_address_does_not_count_toward_the_limit()
    {
        var userId = Ids.New();
        await SeedAsync(userId, Address.MaxPerCustomer);
        (await CreateAsync(userId)).IsFailure.ShouldBeTrue();
        await using (var ctx = CustomersDbContext.Create(db.App))
        {
            (await ctx.Addresses.FirstAsync(a => a.UserId == userId, Ct)).Delete(Now);
            await ctx.SaveChangesAsync(Ct);
        }

        (await CreateAsync(userId)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task The_contract_query_never_returns_another_customers_address()
    {
        var owner = Ids.New();
        await SeedAsync(owner, 1);
        await using var ctx = CustomersDbContext.Create(db.App);
        var id = (await ctx.Addresses.AsNoTracking().SingleAsync(a => a.UserId == owner, Ct)).Id;
        var query = new CustomerAddressQuery(ctx);

        (await query.GetOwnedAsync(id, owner, Ct)).ShouldNotBeNull().CityId.ShouldBe(CityId);
        (await query.GetOwnedAsync(id, Ids.New(), Ct)).ShouldBeNull();
    }
}
