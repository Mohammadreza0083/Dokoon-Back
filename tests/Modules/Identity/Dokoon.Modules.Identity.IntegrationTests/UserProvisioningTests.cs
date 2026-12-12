using System.Globalization;
using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Sessions;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Identity.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class UserProvisioningTests(PostgresFixture db) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var owner = Context(db.Owner);
        await owner.Database.MigrateAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task Concurrent_provisioning_of_one_phone_returns_the_same_user()
    {
        // A real race: both contexts see no user, both insert, one loses on the phone unique index
        // and must re-read the winner instead of surfacing a 500.
        var phone = PhoneNumber.Create(
            "0912" + Random.Shared.Next(0, 9_999_999).ToString("D7", CultureInfo.InvariantCulture)).Value;
        await using var first = Context(db.App);
        await using var second = Context(db.App);

        var results = await Task.WhenAll(
            new UserProvisioning(first, TimeProvider.System).EnsureUserAsync(phone, Ct),
            new UserProvisioning(second, TimeProvider.System).EnsureUserAsync(phone, Ct));

        results.ShouldAllBe(result => result.IsSuccess);
        results[0].Value.ShouldBe(results[1].Value);
        await using var check = Context(db.App);
        (await check.Users.CountAsync(user => user.Phone == phone.Value, Ct)).ShouldBe(1);
    }

    private static IdentityDbContext Context(string connection)
        => new(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseDokoonPostgres(connection, IdentityDbContext.SchemaName, typeof(IdentityDbContext).Assembly).Options);
}
