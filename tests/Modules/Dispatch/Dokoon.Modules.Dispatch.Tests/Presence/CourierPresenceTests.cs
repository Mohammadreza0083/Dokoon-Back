using Dokoon.Modules.Dispatch.Domain.Presence;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Tests.Presence;

public sealed class CourierPresenceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
    private static readonly GeoPoint Position = GeoPoint.Create(35.712345, 51.456789).Value;

    [Fact]
    public void GoOffline_with_active_job_returns_ACTIVE_ORDER()
    {
        var presence = CourierPresence.Create(Ids.New(), null);
        presence.GoOnline(Now).IsSuccess.ShouldBeTrue();
        presence.Occupy(Ids.New());

        var result = presence.GoOffline(Now);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("ACTIVE_ORDER");
        presence.Online.ShouldBeTrue();
    }

    [Fact]
    public void Report_when_offline_without_job_returns_NOT_ONLINE()
    {
        var presence = CourierPresence.Create(Ids.New(), null);

        var result = presence.Report(Position, Now, Now);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("NOT_ONLINE");
    }

    [Fact]
    public void Report_when_offline_with_active_job_is_accepted()
    {
        var presence = CourierPresence.Create(Ids.New(), null);
        presence.Occupy(Ids.New());

        presence.Report(Position, Now, Now).IsSuccess.ShouldBeTrue();
        presence.IsFresh(Now, TimeSpan.FromSeconds(120)).ShouldBeTrue();
    }

    [Fact]
    public void Report_with_older_at_than_stored_is_ignored()
    {
        var presence = CourierPresence.Create(Ids.New(), null);
        presence.GoOnline(Now).IsSuccess.ShouldBeTrue();
        presence.Report(Position, Now, Now).IsSuccess.ShouldBeTrue();
        var olderPosition = GeoPoint.Create(36.789123, 52.678912).Value;

        presence.Report(olderPosition, Now.AddSeconds(-30), Now).IsSuccess.ShouldBeTrue();

        presence.Location.ShouldBe(Position);
        presence.LocatedAt.ShouldBe(Now);
    }

    [Fact]
    public void IsFresh_false_after_fresh_window()
    {
        var presence = CourierPresence.Create(Ids.New(), null);
        var freshFor = TimeSpan.FromSeconds(120);
        presence.GoOnline(Now).IsSuccess.ShouldBeTrue();
        presence.Report(Position, Now, Now).IsSuccess.ShouldBeTrue();

        presence.IsFresh(Now.AddSeconds(119), freshFor).ShouldBeTrue();
        presence.IsFresh(Now.AddSeconds(121), freshFor).ShouldBeFalse();
    }
}
