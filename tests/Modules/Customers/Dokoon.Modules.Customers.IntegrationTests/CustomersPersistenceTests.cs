using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Customers.Domain.Devices;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.Modules.Customers.Infrastructure;
using Dokoon.Modules.Customers.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dokoon.Modules.Customers.IntegrationTests;

/// <summary>E3 T2 (B-19): the customers schema on real Postgres, through the DML-only application role.</summary>
[Collection(nameof(PostgresCollection))]
public sealed class CustomersPersistenceTests(PostgresFixture db) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var owner = CustomersDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private CustomersDbContext App() => CustomersDbContext.Create(db.App);

    private static CustomerProfileRepository Profiles(CustomersDbContext ctx) => new(ctx, new ReferralCodeGenerator(), TimeProvider.System);

    [Fact]
    public async Task The_first_use_creates_one_profile_even_under_parallel_calls()
    {
        var userId = Ids.New();

        var profiles = await Task.WhenAll(Enumerable.Range(0, 10).Select(async _ =>
        {
            await using var ctx = App();
            return await Profiles(ctx).GetOrCreateAsync(userId, Ct);
        }));

        profiles.Select(p => p.ReferralCode).Distinct().Count().ShouldBe(1);
        await using var read = App();
        (await read.Profiles.CountAsync(p => p.Id == userId, Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task Referral_codes_are_unique_in_the_database()
    {
        await using var ctx = App();
        ctx.Profiles.Add(CustomerProfile.Create(Ids.New(), "DUPE2345", Now));
        ctx.Profiles.Add(CustomerProfile.Create(Ids.New(), "DUPE2345", Now));

        var ex = await Should.ThrowAsync<DbUpdateException>(() => ctx.SaveChangesAsync(Ct));
        ex.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
    }

    [Fact]
    public async Task A_referral_code_lookup_ignores_case()
    {
        await using (var ctx = App())
        {
            ctx.Profiles.Add(CustomerProfile.Create(Ids.New(), "CASE2345", Now));
            await ctx.SaveChangesAsync(Ct);
        }

        await using var read = App();
        (await Profiles(read).ReferralCodeExistsAsync("case2345", Ct)).ShouldBeTrue();
        (await Profiles(read).ReferralCodeExistsAsync("NONE2345", Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Deleting_the_account_writes_subject_suspended_to_the_outbox_in_the_same_save()
    {
        var userId = Ids.New();
        await using (var ctx = App())
        {
            var profile = CustomerProfile.Create(userId, "DELE2345", Now);
            ctx.Profiles.Add(profile);
            profile.Delete(Now);
            await ctx.SaveChangesAsync(Ct);
        }

        await using var read = App();
        var message = (await read.Set<OutboxMessage>()
            .Where(m => m.Type.StartsWith("Dokoon.Modules.Identity.Contracts.SubjectSuspended"))
            .ToListAsync(Ct))
            .Single(m => System.Text.Json.JsonSerializer.Deserialize<Dokoon.Modules.Identity.Contracts.SubjectSuspended>(m.Payload)!.UserId == userId);
        message.Type.ShouldStartWith("Dokoon.Modules.Identity.Contracts.SubjectSuspended");
        message.Payload.ShouldContain("account-deleted");
    }

    [Fact]
    public async Task Only_profiles_deleted_30_days_ago_are_due_for_anonymization()
    {
        var old = CustomerProfile.Create(Ids.New(), "OLDD2345", Now.AddDays(-60));
        var recent = CustomerProfile.Create(Ids.New(), "RECE2345", Now.AddDays(-60));
        var live = CustomerProfile.Create(Ids.New(), "LIVE2345", Now.AddDays(-60));
        old.Delete(Now.AddDays(-31));
        recent.Delete(Now.AddDays(-29));
        await using (var ctx = App())
        {
            ctx.Profiles.AddRange(old, recent, live);
            await ctx.SaveChangesAsync(Ct);
        }

        await using var read = App();
        var due = await Profiles(read).DueForAnonymizationAsync(Now - CustomerProfile.RetentionAfterDeletion, 1000, Ct);

        due.Select(p => p.Id).ShouldContain(old.Id);
        due.Select(p => p.Id).ShouldNotContain(recent.Id);
        due.Select(p => p.Id).ShouldNotContain(live.Id);
    }

    [Fact]
    public async Task Settings_are_created_once_with_the_defaults()
    {
        var userId = Ids.New();
        await using (var ctx = App())
        {
            var settings = await new CustomerSettingsRepository(ctx).GetOrCreateAsync(userId, Ct);
            settings.NotifyNews.ShouldBeFalse();
            await ctx.SaveChangesAsync(Ct);
        }

        await using var read = App();
        (await new CustomerSettingsRepository(read).GetOrCreateAsync(userId, Ct)).NotifyOrders.ShouldBeTrue();
        (await read.Settings.CountAsync(s => s.Id == userId, Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task A_push_token_hash_is_unique_and_found_by_hash()
    {
        var hash = "hash-" + Ids.New();
        await using (var ctx = App())
        {
            new PushDeviceRepository(ctx).Add(PushDevice.Register(Ids.New(), PushChannels.Fcm, null, hash, "cipher", Now));
            await ctx.SaveChangesAsync(Ct);
        }

        await using var read = App();
        (await new PushDeviceRepository(read).FindByTokenHashAsync(hash, Ct)).ShouldNotBeNull();
        read.Devices.Add(PushDevice.Register(Ids.New(), PushChannels.Fcm, null, hash, "cipher", Now));
        await Should.ThrowAsync<DbUpdateException>(() => read.SaveChangesAsync(Ct));
    }
}
