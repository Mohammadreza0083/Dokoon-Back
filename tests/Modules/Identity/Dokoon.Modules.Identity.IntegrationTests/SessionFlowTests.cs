using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Application.RefreshSession;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Infrastructure;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.IntegrationTests;

/// <summary>The real stack: Postgres through the DML-only role, Redis, the real handlers and the real unit of work.</summary>
[Collection(nameof(PostgresCollection))]
public sealed class SessionFlowTests(PostgresFixture db, RedisFixture redis) : IClassFixture<RedisFixture>, IAsyncLifetime
{
    private static readonly string Key = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()); // synthetic, built at run time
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
        => PhoneNumber.Create("0912" + Random.Shared.Next(0, 9_999_999).ToString("D7", System.Globalization.CultureInfo.InvariantCulture)).Value;

    private async Task<SessionTokens> SignInAsync(PhoneNumber phone, Audience audience = Audience.Customer)
    {
        await using var context = IdentityDbContext.Create(db.App);
        var unitOfWork = new EfUnitOfWork<IdentityDbContext>(context);
        var issuer = new SessionIssuer(new UserRepository(context), new SessionRepository(context), _tokens, TimeProvider.System);

        await unitOfWork.BeginAsync(Ct);
        var result = await issuer.IssueAsync(phone, audience, "device-1", Ct);
        await unitOfWork.CommitAsync(Ct);
        return result.Value;
    }

    private async Task<Dokoon.SharedKernel.Result<SessionTokens>> RefreshAsync(string refreshToken)
    {
        await using var context = IdentityDbContext.Create(db.App);
        var unitOfWork = new EfUnitOfWork<IdentityDbContext>(context);
        var handler = new RefreshSessionCommandHandler(
            new SessionRepository(context), new UserRepository(context), _revoker, _tokens, TimeProvider.System);

        await unitOfWork.BeginAsync(Ct);
        var result = await handler.Handle(new RefreshSessionCommand(refreshToken), Ct);
        if (result.IsSuccess) { await unitOfWork.CommitAsync(Ct); } else { await unitOfWork.RollbackAsync(Ct); }
        return result;
    }

    private Task<AccessPrincipal?> Validate(string accessToken) => _validator.ValidateAsync(accessToken, Ct);

    [Fact]
    public async Task Signing_in_registers_the_user_once_and_the_access_token_validates()
    {
        var phone = NewPhone();

        var first = await SignInAsync(phone, Audience.Restaurant);
        var second = await SignInAsync(phone);

        first.IsNewUser.ShouldBeTrue();
        second.IsNewUser.ShouldBeFalse();
        second.UserId.ShouldBe(first.UserId);
        var principal = await Validate(first.AccessToken);
        principal.ShouldNotBeNull();
        principal.UserId.ShouldBe(first.UserId);
        principal.Audience.ShouldBe("restaurant");
    }

    [Fact]
    public async Task Only_hashes_are_stored_never_the_tokens()
    {
        var tokens = await SignInAsync(NewPhone());

        await using var read = IdentityDbContext.Create(db.App);
        var stored = await read.Sessions.AsNoTracking().SingleAsync(s => s.AccessTokenHash == _tokens.Hash(tokens.AccessToken), Ct);

        stored.RefreshTokenHash.ShouldBe(_tokens.Hash(tokens.RefreshToken));
        stored.AccessTokenHash.ShouldNotContain(tokens.AccessToken);
        stored.RefreshTokenHash.ShouldNotContain(tokens.RefreshToken);
    }

    [Fact]
    public async Task Revoking_a_session_rejects_its_token_at_once_and_evicts_the_cache_entry()
    {
        var tokens = await SignInAsync(NewPhone());
        var principal = (await Validate(tokens.AccessToken))!;
        (await _cache.GetAsync(_tokens.Hash(tokens.AccessToken), Ct)).ShouldNotBeNull(); // it was cached

        await _revoker.RevokeSessionAsync(principal.SessionId, "logout", DateTimeOffset.UtcNow, Ct);

        (await _cache.GetAsync(_tokens.Hash(tokens.AccessToken), Ct)).ShouldBeNull();
        (await Validate(tokens.AccessToken)).ShouldBeNull();
    }

    [Fact]
    public async Task Refreshing_rotates_the_pair_and_retires_the_old_access_token()
    {
        var first = await SignInAsync(NewPhone());

        var next = (await RefreshAsync(first.RefreshToken)).Value;

        next.AccessToken.ShouldNotBe(first.AccessToken);
        next.RefreshToken.ShouldNotBe(first.RefreshToken);
        (await Validate(next.AccessToken)).ShouldNotBeNull();
        (await Validate(first.AccessToken)).ShouldBeNull();
    }

    [Fact]
    public async Task Reusing_an_old_refresh_token_revokes_the_newest_generation_too()
    {
        var first = await SignInAsync(NewPhone());
        var second = (await RefreshAsync(first.RefreshToken)).Value;
        (await Validate(second.AccessToken)).ShouldNotBeNull();

        var replay = await RefreshAsync(first.RefreshToken); // the copied token is used again

        replay.IsFailure.ShouldBeTrue();
        (await Validate(second.AccessToken)).ShouldBeNull();
        (await RefreshAsync(second.RefreshToken)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Parallel_refresh_with_the_same_token_yields_one_winner_and_revokes_the_family()
    {
        var first = await SignInAsync(NewPhone());

        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => RefreshAsync(first.RefreshToken)));

        results.Count(r => r.IsSuccess).ShouldBe(1);
        var winner = results.Single(r => r.IsSuccess).Value;
        (await Validate(winner.AccessToken)).ShouldBeNull();
        (await RefreshAsync(winner.RefreshToken)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task Revoking_one_family_leaves_the_same_users_other_logins_alone()
    {
        var phone = NewPhone();
        var laptop = await SignInAsync(phone);
        var phoneApp = await SignInAsync(phone);
        var rotated = (await RefreshAsync(laptop.RefreshToken)).Value;
        await RefreshAsync(laptop.RefreshToken); // reuse: the laptop family dies

        (await Validate(rotated.AccessToken)).ShouldBeNull();
        (await Validate(phoneApp.AccessToken)).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_logged_out_session_cannot_be_refreshed()
    {
        var tokens = await SignInAsync(NewPhone());
        var principal = (await Validate(tokens.AccessToken))!;
        await _revoker.RevokeSessionAsync(principal.SessionId, "logout", DateTimeOffset.UtcNow, Ct);

        (await RefreshAsync(tokens.RefreshToken)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task An_unknown_refresh_token_fails_without_side_effects()
    {
        var bystander = await SignInAsync(NewPhone());

        (await RefreshAsync("never-issued-token")).IsFailure.ShouldBeTrue();
        (await Validate(bystander.AccessToken)).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_phone_number_maps_to_one_user_even_under_parallel_first_sign_ins()
    {
        var phone = NewPhone();

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            try { return (SessionTokens?)await SignInAsync(phone); }
            catch (Dokoon.BuildingBlocks.Application.ConcurrencyConflictException) { return null; } // the unique index refused the duplicate
        }));

        results.Where(r => r is not null).Select(r => r!.UserId).Distinct().Count().ShouldBe(1);
    }
}
