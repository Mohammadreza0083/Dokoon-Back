using Dokoon.Modules.Onboarding.Application;
using Dokoon.Modules.Onboarding.Contracts;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Onboarding.Tests.Application;

public sealed class CourierExpiryScannerTests
{
    [Fact]
    public async Task Each_threshold_is_emitted_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(now);
        var userId = Ids.New();
        var docType = Ids.New();
        var expires = DateOnly.FromDateTime(now.AddDays(31).UtcDateTime);
        var store = new ExpiryStore(new ExpiringCourierDocument(userId, docType, expires, null));
        var scanner = new CourierDocumentExpiryScanner(store, clock);

        await scanner.ScanOnceAsync(ct);
        store.Notices.ShouldBeEmpty();

        foreach (var (days, stage) in new[] { (1, "30d"), (23, "7d") })
        {
            clock.Advance(TimeSpan.FromDays(days));
            await scanner.ScanOnceAsync(ct);
            await scanner.ScanOnceAsync(ct);

            var notice = store.Notices.Where(notice => notice.Stage == stage).ShouldHaveSingleItem();
            (notice.UserId, notice.DocTypeId, notice.ExpiresAt).ShouldBe((userId, docType, expires));
        }

        clock.Advance(TimeSpan.FromDays(7));
        await scanner.ScanOnceAsync(ct);
        store.Notices.Select(notice => notice.Stage).ShouldBe(["30d", "7d"]);

        clock.Advance(TimeSpan.FromDays(1));
        await scanner.ScanOnceAsync(ct);
        await scanner.ScanOnceAsync(ct);
        store.Notices.Select(notice => notice.Stage).ShouldBe(["30d", "7d", "expired"]);
        store.Notices.Last().ExpiresAt.ShouldBe(expires);
    }

    [Fact]
    public async Task Moving_directly_into_the_seven_day_window_emits_only_the_current_notice()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(now);
        var expires = DateOnly.FromDateTime(now.AddDays(31).UtcDateTime);
        var store = new ExpiryStore(new ExpiringCourierDocument(Ids.New(), Ids.New(), expires, null));
        var scanner = new CourierDocumentExpiryScanner(store, clock);
        await scanner.ScanOnceAsync(ct);
        store.Notices.ShouldBeEmpty();

        clock.Advance(TimeSpan.FromDays(26));
        await scanner.ScanOnceAsync(ct);

        store.Notices.ShouldHaveSingleItem().Stage.ShouldBe("7d");
    }

    private sealed class ExpiryStore(ExpiringCourierDocument document) : ICourierDocumentExpiryStore
    {
        private ExpiringCourierDocument _current = document;
        public List<CourierDocumentExpiring> Notices { get; } = [];

        public Task<IReadOnlyList<ExpiringCourierDocument>> ApprovedExpiringByAsync(DateOnly through, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<ExpiringCourierDocument>>(_current.ExpiresAt <= through ? [_current] : []);

        public Task RecordNoticeAsync(CourierDocumentExpiring notice, CancellationToken ct)
        {
            Notices.Add(notice);
            _current = _current with { LastNotice = notice.Stage };
            return Task.CompletedTask;
        }
    }
}
