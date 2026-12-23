using Dokoon.Modules.Dispatch.Domain.Jobs;

namespace Dokoon.Modules.Dispatch.Tests;

public sealed class ScheduledDispatchTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Preparation_extension_reschedules_before_start_and_ready_can_start_early()
    {
        var job = DeliveryJob.Open(Ids.New(), false, 0, 500, Now);
        var city = Ids.New();
        var policy = DispatchWavePolicy.Default;

        job.ScheduleSearch(city, Now.AddMinutes(6));
        job.BeginWave(Now.AddMinutes(5), policy).ShouldBeNull();
        job.ScheduleSearch(city, Now.AddMinutes(8));
        job.BeginWave(Now.AddMinutes(6), policy).ShouldBeNull();
        job.ScheduleSearch(city, Now.AddMinutes(7));

        var plan = job.BeginWave(Now.AddMinutes(7), policy);
        plan.ShouldNotBeNull();
        plan.RadiusKm.ShouldBe(3d);
        plan.ExpiresAt.ShouldBe(Now.AddMinutes(8));
        job.SearchStartedAt.ShouldBe(Now.AddMinutes(7));
        job.ScheduleSearch(city, Now.AddMinutes(12));
        job.SearchStartedAt.ShouldBe(Now.AddMinutes(7));
    }

    [Fact]
    public void Empty_waves_keep_their_deadlines_and_city_repeats_offer_again_after_not_found()
    {
        var job = DeliveryJob.Open(Ids.New(), false, 0, 500, Now);
        var city = Ids.New();
        var courier = Ids.New();
        var policy = DispatchWavePolicy.Default;
        job.ScheduleSearch(city, Now);

        job.BeginWave(Now, policy).ShouldNotBeNull();
        var first = job.OfferInCurrentWave([courier], Now).ShouldHaveSingleItem();
        first.ExpiresAt.ShouldBe(Now.AddMinutes(1));
        job.BeginWave(Now.AddSeconds(59), policy).ShouldBeNull();

        job.BeginWave(Now.AddMinutes(1), policy)!.RadiusKm.ShouldBe(6d);
        job.BeginWave(Now.AddSeconds(119), policy).ShouldBeNull();
        job.BeginWave(Now.AddMinutes(2), policy)!.RadiusKm.ShouldBeNull();
        job.FirstCycleExhaustedAt.ShouldBeNull();
        job.BeginWave(Now.AddMinutes(3), policy)!.RadiusKm.ShouldBeNull();
        job.FirstCycleExhaustedAt.ShouldBe(Now.AddMinutes(3));

        var repeated = job.OfferInCurrentWave([courier, courier], Now.AddMinutes(3)).ShouldHaveSingleItem();
        repeated.Id.ShouldNotBe(first.Id);
        repeated.ExpiresAt.ShouldBe(Now.AddMinutes(4));
        job.OfferInCurrentWave([courier], Now.AddMinutes(3)).ShouldBeEmpty();
        job.Accept(first.Id, courier, Now.AddMinutes(3)).IsFailure.ShouldBeTrue();
        job.Accept(repeated.Id, courier, Now.AddMinutes(3)).IsSuccess.ShouldBeTrue();
        job.BeginWave(Now.AddMinutes(4), policy).ShouldBeNull();
    }
}
