using Dokoon.Modules.Dispatch.Domain.Jobs;

namespace Dokoon.Modules.Dispatch.Tests;

public sealed class NoCourierChoiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Pickup_claim_is_immutable_and_prevents_any_later_courier_acceptance()
    {
        var (job, courier, offer) = OpenAfterFinalWave();
        var at = Now.AddMinutes(3);
        var pickup = job.SelectNoCourierChoice("PICKUP", at).Value;
        job.Status.ShouldBe(JobStatus.Canceled);
        job.Accept(offer.Id, courier, at).IsFailure.ShouldBeTrue();
        job.SelectNoCourierChoice("PICKUP", at.AddSeconds(12)).Value.ShouldBe(pickup);
        job.SelectNoCourierChoice("CANCEL", at.AddSeconds(12)).Error.Code.ShouldBe("INVALID_TRANSITION");
    }

    [Fact]
    public void Winner_before_pickup_returns_courier_found_and_wait_keeps_existing_offers()
    {
        var (job, courier, offer) = OpenAfterFinalWave();
        var at = Now.AddMinutes(3);

        job.SelectNoCourierChoice("WAIT", at).IsSuccess.ShouldBeTrue();
        job.Status.ShouldBe(JobStatus.Offering);
        job.Accept(offer.Id, courier, at).IsSuccess.ShouldBeTrue();
        job.SelectNoCourierChoice("PICKUP", at).Error.Code.ShouldBe("COURIER_FOUND");
    }

    private static (DeliveryJob Job, Guid Courier, DeliveryOffer Offer) OpenAfterFinalWave()
    {
        var job = DeliveryJob.Open(Ids.New(), false, 0, 700, Now);
        var courier = Ids.New();
        job.ScheduleSearch(Ids.New(), Now);
        for (int wave = 0; wave <= 3; wave++)
        {
            job.BeginWave(Now.AddMinutes(wave), DispatchWavePolicy.Default).ShouldNotBeNull();
        }

        return (job, courier, job.OfferInCurrentWave([courier], Now.AddMinutes(3)).ShouldHaveSingleItem());
    }
}
