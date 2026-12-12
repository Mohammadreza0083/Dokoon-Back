using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Onboarding.Application;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Partners;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Onboarding;

/// <summary>
/// The expiry store runs from a background job that may overlap itself across instances or restarts.
/// A stage is recorded once: the second caller must neither change the row nor publish another event.
/// </summary>
public sealed class CourierDocumentExpiryTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_stage_is_recorded_once_across_instances_and_leaves_the_scan()
    {
        var userId = Ids.New();
        var docTypeId = Ids.New();
        var yesterday = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));
        await using (var seed = OnboardingDbContext.Create(fx.AppConnection))
        {
            var document = PartnerDocument.Submit(userId, DocumentOwner.Courier, docTypeId, Ids.New(), DateTimeOffset.UtcNow);
            document.Approve(yesterday);
            seed.PartnerDocuments.Add(document);
            await seed.SaveChangesAsync(Ct);
        }

        await using var first = OnboardingDbContext.Create(fx.AppConnection);
        await using var second = OnboardingDbContext.Create(fx.AppConnection);
        var notice = new CourierDocumentExpiring(Ids.New(), DateTimeOffset.UtcNow, userId, docTypeId, yesterday, "expired");

        // Two instances scan at the same time: the row lock makes the second one see the first stage.
        await Task.WhenAll(
            new CourierDocumentExpiryStore(first).RecordNoticeAsync(notice, Ct),
            new CourierDocumentExpiryStore(second).RecordNoticeAsync(notice with { EventId = Ids.New() }, Ct));

        await using var check = OnboardingDbContext.Create(fx.AppConnection);
        var stored = await check.PartnerDocuments.SingleAsync(row => row.OwnerUserId == userId && row.DocTypeId == docTypeId, Ct);
        stored.LastExpiryNotice.ShouldBe("expired");
        (await check.Set<OutboxMessage>().CountAsync(message => message.Type.Contains(nameof(CourierDocumentExpiring)), Ct)).ShouldBe(1);

        var remaining = await new CourierDocumentExpiryStore(check)
            .ApprovedExpiringByAsync(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30), Ct);
        remaining.ShouldNotContain(row => row.UserId == userId && row.DocTypeId == docTypeId);
    }
}
