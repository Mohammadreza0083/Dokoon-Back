using Dokoon.Modules.Identity.Domain.Sessions;

namespace Dokoon.Modules.Identity.Tests.Domain;

public sealed class SessionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.CreateVersion7();

    private static Session Start(Audience audience = Audience.Customer)
        => Session.Start(UserId, audience, "access-hash-1", "refresh-hash-1", "device-1", Now);

    [Fact]
    public void Start_stores_only_the_hashes_and_sets_the_lifetimes()
    {
        var session = Start();

        session.Id.ShouldNotBe(Guid.Empty);
        session.FamilyId.ShouldNotBe(Guid.Empty);
        session.UserId.ShouldBe(UserId);
        session.Audience.ShouldBe(Audience.Customer);
        session.AccessTokenHash.ShouldBe("access-hash-1");
        session.RefreshTokenHash.ShouldBe("refresh-hash-1");
        session.DeviceId.ShouldBe("device-1");
        session.CreatedAt.ShouldBe(Now);
        session.FamilyStartedAt.ShouldBe(Now);
        session.AccessExpiresAt.ShouldBe(Now.AddMinutes(15));
        session.RefreshExpiresAt.ShouldBe(Now.AddDays(30));
        session.RotatedAt.ShouldBeNull();
        session.RevokedAt.ShouldBeNull();
    }

    [Fact]
    public void Admin_sessions_are_short_lived()
        => Start(Audience.Admin).RefreshExpiresAt.ShouldBe(Now.AddHours(12));

    [Fact]
    public void Browser_sessions_refuse_rotation_at_the_inactivity_deadline()
    {
        var session = Session.Start(UserId, Audience.Admin, "access", "refresh", SessionPolicy.AdminBrowserDeviceId, Now);
        session.Rotate("new-access", "new-refresh", Now.AddMinutes(15)).Error.ShouldBe(SessionErrors.RefreshExpired);
    }

    [Fact]
    public void Every_login_starts_its_own_family()
        => Start().FamilyId.ShouldNotBe(Start().FamilyId);

    [Fact]
    public void The_access_token_is_valid_until_it_expires()
    {
        var session = Start();
        session.IsAccessValid(Now.AddMinutes(14).AddSeconds(59)).ShouldBeTrue();
        session.IsAccessValid(Now.AddMinutes(15)).ShouldBeFalse();
    }

    [Fact]
    public void Rotate_starts_the_next_generation_in_the_same_family()
    {
        var first = Start();
        var at = Now.AddMinutes(1);

        var next = first.Rotate("access-hash-2", "refresh-hash-2", at).Value;

        next.Id.ShouldNotBe(first.Id);
        next.FamilyId.ShouldBe(first.FamilyId);
        next.FamilyStartedAt.ShouldBe(first.FamilyStartedAt);
        next.UserId.ShouldBe(first.UserId);
        next.Audience.ShouldBe(first.Audience);
        next.DeviceId.ShouldBe(first.DeviceId);
        next.AccessTokenHash.ShouldBe("access-hash-2");
        next.RefreshTokenHash.ShouldBe("refresh-hash-2");
        next.AccessExpiresAt.ShouldBe(at.AddMinutes(15));
        next.RotatedAt.ShouldBeNull();
        first.RotatedAt.ShouldBe(at);
    }

    [Fact]
    public void The_old_access_token_stops_working_once_the_session_is_rotated()
    {
        var first = Start();
        first.Rotate("a2", "r2", Now.AddMinutes(1));

        first.IsAccessValid(Now.AddMinutes(2)).ShouldBeFalse();
    }

    [Fact]
    public void Presenting_a_rotated_refresh_token_again_is_reported_as_reuse()
    {
        var first = Start();
        first.Rotate("a2", "r2", Now.AddMinutes(1));

        first.Rotate("a3", "r3", Now.AddMinutes(2)).Error.ShouldBe(SessionErrors.RefreshReused);
    }

    [Fact]
    public void An_expired_refresh_token_cannot_rotate()
        => Start().Rotate("a2", "r2", Now.AddDays(30)).Error.ShouldBe(SessionErrors.RefreshExpired);

    [Fact]
    public void A_revoked_session_cannot_rotate_and_is_not_reported_as_reuse()
    {
        var session = Start();
        session.Revoke("logout", Now.AddMinutes(1));

        session.Rotate("a2", "r2", Now.AddMinutes(2)).Error.ShouldBe(SessionErrors.Revoked);
    }

    [Fact]
    public void Revoke_is_idempotent_and_keeps_the_first_reason_and_time()
    {
        var session = Start();
        session.Revoke("logout", Now.AddMinutes(1));
        session.Revoke("ban", Now.AddMinutes(5));

        session.RevokedAt.ShouldBe(Now.AddMinutes(1));
        session.RevokeReason.ShouldBe("logout");
        session.IsAccessValid(Now.AddMinutes(2)).ShouldBeFalse();
    }

    [Fact]
    public void Rotation_slides_the_refresh_window()
    {
        var next = Start().Rotate("a2", "r2", Now.AddDays(10)).Value;
        next.RefreshExpiresAt.ShouldBe(Now.AddDays(40));
    }

    [Fact]
    public void A_customer_login_never_outlives_ninety_days_however_often_it_rotates()
    {
        var session = Start();
        foreach (var day in new[] { 25, 50, 75 })
        {
            session = session.Rotate("a" + day, "r" + day, Now.AddDays(day)).Value;
        }

        session.RefreshExpiresAt.ShouldBe(Now.AddDays(90)); // 75 + 30 would be day 105
    }

    [Fact]
    public void An_admin_login_never_outlives_twelve_hours()
        => Start(Audience.Admin).Rotate("a2", "r2", Now.AddHours(11)).Value.RefreshExpiresAt.ShouldBe(Now.AddHours(12));
}
