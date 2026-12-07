using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Application.Suspension;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.IntegrationTests;

/// <summary>E3 T1 (B-15): suspension and deletion on real Postgres (app role) and Redis.</summary>
[Collection(nameof(PostgresCollection))]
public sealed class SuspensionFlowTests(PostgresFixture db, RedisFixture redis) : IClassFixture<RedisFixture>, IAsyncLifetime
{
    private static readonly string Key = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)(i + 7)).ToArray()); // synthetic, built at run time
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TokenService _tokens = new(Options.Create(new IdentityOptions { TokenHashKey = Key }));
    private RedisSessionCache _cache = null!;
    private SessionRevoker _revoker = null!;
    private OpaqueSessionValidator _validator = null!;

    public async ValueTask InitializeAsync()
    {
        await using var owner = IdentityDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct);

        var factory = new Factory(db.App);
        _cache = new RedisSessionCache(new SessionRedis(redis.ConnectionString));
        _revoker = new SessionRevoker(factory, _cache);
        _validator = new OpaqueSessionValidator(_tokens, _cache, new SessionLookup(factory), TimeProvider.System, NullLogger<OpaqueSessionValidator>.Instance);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class Factory(string connection) : IDbContextFactory<IdentityDbContext>
    {
        public IdentityDbContext CreateDbContext() => IdentityDbContext.Create(connection);
    }

    private static PhoneNumber NewPhone()
        => PhoneNumber.Create("0913" + Random.Shared.Next(0, 9_999_999).ToString("D7", System.Globalization.CultureInfo.InvariantCulture)).Value;

    private async Task<SessionTokens> SignInAsync(PhoneNumber phone, Audience audience = Audience.Customer)
    {
        await using var context = IdentityDbContext.Create(db.App);
        var unitOfWork = new EfUnitOfWork<IdentityDbContext>(context);
        var issuer = new SessionIssuer(new UserRepository(context), new SessionRepository(context), _tokens, TimeProvider.System);

        await unitOfWork.BeginAsync(Ct);
        var result = await issuer.IssueAsync(phone, audience, "device-1", Ct);
        await unitOfWork.CommitAsync(Ct);
        result.IsSuccess.ShouldBeTrue();
        return result.Value;
    }

    private async Task<Result> SuspendAsync(Guid userId, string reason, Guid? messageId = null, bool rollback = false)
    {
        await using var context = IdentityDbContext.Create(db.App);
        var unitOfWork = new EfUnitOfWork<IdentityDbContext>(context);
        var handler = new SuspendUserCommandHandler(
            new UserRepository(context), _revoker, new IdentityMessageInbox(new InboxGuard<IdentityDbContext>(context)), TimeProvider.System);

        await unitOfWork.BeginAsync(Ct);
        var result = await handler.Handle(new SuspendUserCommand(userId, reason, messageId), Ct);
        if (result.IsSuccess && !rollback) { await unitOfWork.CommitAsync(Ct); } else { await unitOfWork.RollbackAsync(Ct); }
        return result;
    }

    private async Task<User> LoadAsync(Guid userId)
    {
        await using var read = IdentityDbContext.Create(db.App);
        return await read.Users.AsNoTracking().SingleAsync(u => u.Id == userId, Ct);
    }

    [Fact]
    public async Task Suspension_revokes_every_session_of_the_user()
    {
        var phone = NewPhone();
        var customer = await SignInAsync(phone);
        var restaurant = await SignInAsync(phone, Audience.Restaurant);
        var other = await SignInAsync(NewPhone());

        (await SuspendAsync(customer.UserId, SuspensionReasons.Banned)).IsSuccess.ShouldBeTrue();

        (await _validator.ValidateAsync(customer.AccessToken, Ct)).ShouldBeNull();
        (await _validator.ValidateAsync(restaurant.AccessToken, Ct)).ShouldBeNull();
        (await _validator.ValidateAsync(other.AccessToken, Ct)).ShouldNotBeNull();
        (await LoadAsync(customer.UserId)).Status.ShouldBe(UserStatus.Suspended);

        await using var read = IdentityDbContext.Create(db.App);
        (await read.Sessions.AsNoTracking().Where(s => s.UserId == customer.UserId).AllAsync(s => s.RevokedAt != null && s.RevokeReason == SuspensionReasons.Banned, Ct))
            .ShouldBeTrue();
    }

    [Fact]
    public async Task Revocation_evicts_every_cache_entry()
    {
        var phone = NewPhone();
        var first = await SignInAsync(phone);
        var second = await SignInAsync(phone, Audience.Courier);
        await _validator.ValidateAsync(first.AccessToken, Ct);
        await _validator.ValidateAsync(second.AccessToken, Ct);
        (await _cache.GetAsync(_tokens.Hash(first.AccessToken), Ct)).ShouldNotBeNull();

        var revoked = await _revoker.RevokeAllForUserAsync(first.UserId, SuspensionReasons.Banned, DateTimeOffset.UtcNow, Ct);

        revoked.ShouldBe(2);
        (await _cache.GetAsync(_tokens.Hash(first.AccessToken), Ct)).ShouldBeNull();
        (await _cache.GetAsync(_tokens.Hash(second.AccessToken), Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Revocation_survives_a_rollback_of_the_command()
    {
        var tokens = await SignInAsync(NewPhone());

        await SuspendAsync(tokens.UserId, SuspensionReasons.Banned, rollback: true);

        (await _validator.ValidateAsync(tokens.AccessToken, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Duplicate_event_is_processed_once()
    {
        var tokens = await SignInAsync(NewPhone());
        var messageId = Ids.New();
        await SuspendAsync(tokens.UserId, SuspensionReasons.Banned, messageId);
        await using (var ctx = IdentityDbContext.Create(db.App))
        {
            (await ctx.Users.SingleAsync(u => u.Id == tokens.UserId, Ct)).Reinstate();
            await ctx.SaveChangesAsync(Ct);
        }

        // The same event again must not suspend the reinstated user a second time.
        (await SuspendAsync(tokens.UserId, SuspensionReasons.Banned, messageId)).IsSuccess.ShouldBeTrue();

        (await LoadAsync(tokens.UserId)).Status.ShouldBe(UserStatus.Active);
    }

    [Fact]
    public async Task Deleted_users_phone_can_register_again()
    {
        var phone = NewPhone();
        var old = await SignInAsync(phone);

        await SuspendAsync(old.UserId, SuspensionReasons.AccountDeleted);
        var fresh = await SignInAsync(phone);

        fresh.IsNewUser.ShouldBeTrue();
        fresh.UserId.ShouldNotBe(old.UserId);
        var deleted = await LoadAsync(old.UserId);
        deleted.Status.ShouldBe(UserStatus.Deleted);
        deleted.DeletedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task Reinstated_user_can_sign_in_again()
    {
        var phone = NewPhone();
        var tokens = await SignInAsync(phone);
        await SuspendAsync(tokens.UserId, SuspensionReasons.Banned);

        await using (var context = IdentityDbContext.Create(db.App))
        {
            var unitOfWork = new EfUnitOfWork<IdentityDbContext>(context);
            var handler = new ReinstateUserCommandHandler(new UserRepository(context), new IdentityMessageInbox(new InboxGuard<IdentityDbContext>(context)));
            await unitOfWork.BeginAsync(Ct);
            (await handler.Handle(new ReinstateUserCommand(tokens.UserId), Ct)).IsSuccess.ShouldBeTrue();
            await unitOfWork.CommitAsync(Ct);
        }

        var again = await SignInAsync(phone);
        again.UserId.ShouldBe(tokens.UserId);
        (await _validator.ValidateAsync(again.AccessToken, Ct)).ShouldNotBeNull();
    }
}
