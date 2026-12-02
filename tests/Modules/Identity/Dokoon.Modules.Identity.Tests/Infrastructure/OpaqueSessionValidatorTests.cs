using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Infrastructure.Sessions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Identity.Tests.Infrastructure;

public sealed class OpaqueSessionValidatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private readonly ITokenService _tokens = Substitute.For<ITokenService>();
    private readonly ISessionCache _cache = Substitute.For<ISessionCache>();
    private readonly ISessionLookup _lookup = Substitute.For<ISessionLookup>();
    private readonly FakeTimeProvider _clock = new(Now);
    private readonly CachedSession _session = new(Guid.CreateVersion7(), Guid.CreateVersion7(), "customer", Now.AddMinutes(10));

    public OpaqueSessionValidatorTests() => _tokens.Hash("token").Returns("h:token");

    private OpaqueSessionValidator Validator() => new(_tokens, _cache, _lookup, _clock, NullLogger<OpaqueSessionValidator>.Instance);

    [Fact]
    public async Task A_cache_hit_answers_without_touching_the_database()
    {
        _cache.GetAsync("h:token", Arg.Any<CancellationToken>()).Returns(_session);

        var principal = await Validator().ValidateAsync("token", CancellationToken.None);

        principal.ShouldBe(new(_session.UserId, "customer", _session.SessionId));
        await _lookup.DidNotReceiveWithAnyArgs().FindActiveByAccessHashAsync(default!, default, default);
    }

    [Fact]
    public async Task A_cache_miss_reads_the_database_and_caches_for_at_most_a_minute()
    {
        _lookup.FindActiveByAccessHashAsync("h:token", Now, Arg.Any<CancellationToken>()).Returns(_session);

        var principal = await Validator().ValidateAsync("token", CancellationToken.None);

        principal!.SessionId.ShouldBe(_session.SessionId);
        await _cache.Received(1).SetAsync("h:token", _session, TimeSpan.FromSeconds(60), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_cache_lifetime_never_exceeds_the_access_token_lifetime()
    {
        var shortLived = _session with { AccessExpiresAt = Now.AddSeconds(20) };
        _lookup.FindActiveByAccessHashAsync("h:token", Now, Arg.Any<CancellationToken>()).Returns(shortLived);

        await Validator().ValidateAsync("token", CancellationToken.None);

        await _cache.Received(1).SetAsync("h:token", shortLived, TimeSpan.FromSeconds(20), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_unknown_token_is_rejected_and_nothing_is_cached()
    {
        var principal = await Validator().ValidateAsync("token", CancellationToken.None);

        principal.ShouldBeNull();
        await _cache.DidNotReceiveWithAnyArgs().SetAsync(default!, default!, default, default);
    }

    [Fact]
    public async Task A_cached_entry_past_its_expiry_is_ignored_and_checked_against_the_database()
    {
        _cache.GetAsync("h:token", Arg.Any<CancellationToken>()).Returns(_session with { AccessExpiresAt = Now });

        (await Validator().ValidateAsync("token", CancellationToken.None)).ShouldBeNull();
        await _lookup.Received(1).FindActiveByAccessHashAsync("h:token", Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_redis_outage_falls_back_to_the_database_instead_of_failing_requests()
    {
        _cache.GetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns<Task<CachedSession?>>(_ => throw new InvalidOperationException("redis down"));
        _cache.SetAsync(Arg.Any<string>(), Arg.Any<CachedSession>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(_ => throw new InvalidOperationException("redis down"));
        _lookup.FindActiveByAccessHashAsync("h:token", Now, Arg.Any<CancellationToken>()).Returns(_session);

        (await Validator().ValidateAsync("token", CancellationToken.None))!.SessionId.ShouldBe(_session.SessionId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_empty_token_is_rejected_without_any_lookup(string token)
    {
        (await Validator().ValidateAsync(token, CancellationToken.None)).ShouldBeNull();
        await _lookup.DidNotReceiveWithAnyArgs().FindActiveByAccessHashAsync(default!, default, default);
    }

    [Fact]
    public async Task Only_the_hash_of_the_token_is_ever_passed_on()
    {
        await Validator().ValidateAsync("token", CancellationToken.None);

        await _cache.DidNotReceive().GetAsync("token", Arg.Any<CancellationToken>());
        await _lookup.DidNotReceive().FindActiveByAccessHashAsync("token", Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }
}
