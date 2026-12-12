using Dokoon.Modules.Onboarding.Application;
using Dokoon.Modules.Onboarding.Contracts;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Onboarding.Tests.Application;

public sealed class CourierExpiryScannerTimeZoneTests
{
    [Fact]
    public async Task Today_is_the_Tehran_civil_date_not_the_UTC_date()
    {
        var ct = TestContext.Current.CancellationToken;
        // 21:00 UTC on 11 Dec is 00:30 on 12 Dec in Tehran (+03:30).
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 11, 21, 0, 0, TimeSpan.Zero));
        // Exactly 30 days after the Tehran date but 31 after the UTC date: only Tehran includes it.
        var expires = new DateOnly(2027, 1, 11);
        var store = new ExpiryStore(new ExpiringCourierDocument(Ids.New(), Ids.New(), expires, null));

        await new CourierDocumentExpiryScanner(store, clock).ScanOnceAsync(ct);

        store.Notices.ShouldHaveSingleItem().Stage.ShouldBe("30d");
    }

    private sealed class ExpiryStore(ExpiringCourierDocument document) : ICourierDocumentExpiryStore
    {
        public List<CourierDocumentExpiring> Notices { get; } = [];

        public Task<IReadOnlyList<ExpiringCourierDocument>> ApprovedExpiringByAsync(DateOnly through, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<ExpiringCourierDocument>>(document.ExpiresAt <= through ? [document] : []);

        public Task RecordNoticeAsync(CourierDocumentExpiring notice, CancellationToken ct)
        {
            Notices.Add(notice);
            return Task.CompletedTask;
        }
    }
}
