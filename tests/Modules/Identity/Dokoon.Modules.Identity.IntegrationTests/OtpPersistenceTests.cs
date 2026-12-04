using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Sessions;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Identity.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class OtpPersistenceTests(PostgresFixture db) : IAsyncLifetime
{
    private static readonly DataProtectionOtpCodeProtector Protector =
        new(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider(), TimeProvider.System);

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Migrations run as the owner role, the application uses the DML-only role: same as production.
    public async ValueTask InitializeAsync()
    {
        await using var owner = Context(db.Owner);
        await owner.Database.MigrateAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static IdentityDbContext Context(string connection)
        => new(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseDokoonPostgres(connection, IdentityDbContext.SchemaName, typeof(IdentityDbContext).Assembly).Options);

    private sealed class Factory(string connection) : IDbContextFactory<IdentityDbContext>
    {
        public IdentityDbContext CreateDbContext() => Context(connection);
    }

    private static PhoneNumber UniquePhone() => PhoneNumber.Create("0912" + Random.Shared.Next(0, 9_999_999).ToString("D7", System.Globalization.CultureInfo.InvariantCulture)).Value;

    private async Task<OtpChallenge> SaveAsync(PhoneNumber phone, DateTimeOffset createdAt, string? ip = "10.0.0.1", string? device = "device-1")
    {
        await using var context = Context(db.App);
        var challenge = OtpChallenge.Issue(phone, "hash", ip, device, createdAt);
        new OtpChallengeRepository(context).Add(challenge);
        await context.SaveChangesAsync(Ct);
        return challenge;
    }

    [Fact]
    public async Task A_challenge_round_trips_with_utc_times()
    {
        var phone = UniquePhone();
        var saved = await SaveAsync(phone, Now);

        await using var context = Context(db.App);
        var loaded = await new OtpChallengeRepository(context).GetLatestAsync(phone, Ct);

        loaded.ShouldNotBeNull();
        loaded.Id.ShouldBe(saved.Id);
        loaded.CodeHash.ShouldBe("hash");
        loaded.ExpiresAt.ShouldBe(Now + OtpPolicy.Lifetime);
        loaded.ExpiresAt.Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public async Task Latest_active_ignores_expired_and_consumed_challenges()
    {
        var phone = UniquePhone();
        await SaveAsync(phone, Now.AddMinutes(-10));             // expired
        var consumed = await SaveAsync(phone, Now.AddSeconds(-30));
        await using (var context = Context(db.App))
        {
            var c = await context.OtpChallenges.SingleAsync(x => x.Id == consumed.Id, Ct);
            c.Consume(Now.AddSeconds(-20));
            await context.SaveChangesAsync(Ct);
        }

        await using var read = Context(db.App);
        (await new OtpChallengeRepository(read).GetLatestActiveAsync(phone, Now, Ct)).ShouldBeNull();

        var fresh = await SaveAsync(phone, Now.AddSeconds(-5));
        (await new OtpChallengeRepository(read).GetLatestActiveAsync(phone, Now, Ct))!.Id.ShouldBe(fresh.Id);
    }

    [Fact]
    public async Task Counts_issued_challenges_per_phone_ip_and_device_inside_the_window()
    {
        var phone = UniquePhone();
        var ip = $"10.9.{Random.Shared.Next(255)}.{Random.Shared.Next(255)}";
        var device = Guid.NewGuid().ToString();
        await SaveAsync(phone, Now.AddHours(-2), ip, device);    // outside the window
        await SaveAsync(phone, Now.AddMinutes(-30), ip, device);
        await SaveAsync(phone, Now.AddMinutes(-1), ip, device);

        await using var context = Context(db.App);
        var repository = new OtpChallengeRepository(context);
        var since = Now - OtpPolicy.ThrottleWindow;

        (await repository.CountIssuedSinceAsync(phone, since, Ct)).ShouldBe(2);
        (await repository.CountIssuedFromIpSinceAsync(ip, since, Ct)).ShouldBe(2);
        (await repository.CountIssuedFromDeviceSinceAsync(device, since, Ct)).ShouldBe(2);
    }

    [Fact]
    public async Task The_gate_allows_exactly_max_attempts()
    {
        var challenge = await SaveAsync(UniquePhone(), Now);
        var gate = new OtpAttemptGate(new Factory(db.App));

        for (var i = 0; i < OtpPolicy.MaxAttempts; i++)
        {
            (await gate.TryReserveAttemptAsync(challenge.Id, Now.AddSeconds(10), Ct)).ShouldBeTrue();
        }

        (await gate.TryReserveAttemptAsync(challenge.Id, Now.AddSeconds(10), Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Parallel_guesses_never_get_more_than_max_attempts()
    {
        var challenge = await SaveAsync(UniquePhone(), Now);
        var gate = new OtpAttemptGate(new Factory(db.App));

        var results = await Task.WhenAll(Enumerable.Range(0, 25)
            .Select(_ => gate.TryReserveAttemptAsync(challenge.Id, Now.AddSeconds(10), Ct)));

        results.Count(ok => ok).ShouldBe(OtpPolicy.MaxAttempts);
    }

    [Fact]
    public async Task The_gate_refuses_expired_and_consumed_challenges()
    {
        var expired = await SaveAsync(UniquePhone(), Now);
        var gate = new OtpAttemptGate(new Factory(db.App));
        (await gate.TryReserveAttemptAsync(expired.Id, Now + OtpPolicy.Lifetime, Ct)).ShouldBeFalse();

        var consumed = await SaveAsync(UniquePhone(), Now);
        await using (var context = Context(db.App))
        {
            var c = await context.OtpChallenges.SingleAsync(x => x.Id == consumed.Id, Ct);
            c.Consume(Now.AddSeconds(5));
            await context.SaveChangesAsync(Ct);
        }

        (await gate.TryReserveAttemptAsync(consumed.Id, Now.AddSeconds(10), Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_reserved_attempt_survives_when_the_command_transaction_rolls_back()
    {
        var challenge = await SaveAsync(UniquePhone(), Now);
        var gate = new OtpAttemptGate(new Factory(db.App));

        await using (var command = Context(db.App))
        {
            var unitOfWork = new EfUnitOfWork<IdentityDbContext>(command);
            await unitOfWork.BeginAsync(Ct);
            (await gate.TryReserveAttemptAsync(challenge.Id, Now.AddSeconds(10), Ct)).ShouldBeTrue();
            await unitOfWork.RollbackAsync(Ct); // what TransactionBehavior does for a wrong code
        }

        await using var read = Context(db.App);
        (await read.OtpChallenges.AsNoTracking().SingleAsync(x => x.Id == challenge.Id, Ct)).Attempts.ShouldBe(1);
    }

    [Fact]
    public async Task The_same_challenge_cannot_be_consumed_twice_by_parallel_sign_ins()
    {
        var challenge = await SaveAsync(UniquePhone(), Now);
        await using var first = Context(db.App);
        await using var second = Context(db.App);
        (await first.OtpChallenges.SingleAsync(x => x.Id == challenge.Id, Ct)).Consume(Now.AddSeconds(5));
        (await second.OtpChallenges.SingleAsync(x => x.Id == challenge.Id, Ct)).Consume(Now.AddSeconds(5));

        await first.SaveChangesAsync(Ct);

        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Parallel_requests_for_one_phone_issue_only_one_code()
    {
        var phone = UniquePhone().Value;
        var sms = new FakeSmsSender();

        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(async _ =>
        {
            await using var context = Context(db.App);
            var unitOfWork = new EfUnitOfWork<IdentityDbContext>(context);
            var handler = new RequestOtpCommandHandler(
                new OtpChallengeRepository(context), new RandomOtpCodeGenerator(), new OtpHasher(), sms, Protector, new UserRepository(context), TimeProvider.System);

            await unitOfWork.BeginAsync(Ct);
            var result = await handler.Handle(new RequestOtpCommand(phone, null, null), Ct);
            if (result.IsSuccess) { await unitOfWork.CommitAsync(Ct); } else { await unitOfWork.RollbackAsync(Ct); }
            return result;
        }));

        results.Count(r => r.IsSuccess).ShouldBe(1);
        // E3 T5: nothing is sent inside the transaction; exactly one SMS request waits in the outbox.
        sms.Sent.ShouldBeEmpty();
        await using var read = Context(db.App);
        (await read.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM identity.outbox_messages WHERE type LIKE '%OtpSmsRequested%' AND payload LIKE {"%" + phone + "%"}").SingleAsync(Ct))
            .ShouldBe(1);
    }
}
