using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.SharedKernel;
using NSubstitute;

namespace Dokoon.Modules.Dispatch.Tests.Jobs;

public sealed class DeliveryJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(180);

    [Fact]
    public void Accept_expired_offer_returns_OFFER_UNAVAILABLE()
    {
        var job = OpenJob();
        var courier = Ids.New();
        var offer = job.StartWave([courier], Now, Ttl).ShouldHaveSingleItem();
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(offer.ExpiresAt);

        job.Accept(offer.Id, courier, clock.GetUtcNow()).Error.Code.ShouldBe("OFFER_UNAVAILABLE");
        job.Status.ShouldBe(JobStatus.Offering);
        job.CourierUserId.ShouldBeNull();
    }

    [Fact]
    public void Accept_on_assigned_job_returns_OFFER_UNAVAILABLE()
    {
        var job = OpenJob();
        var winner = Ids.New();
        var other = Ids.New();
        var offers = job.StartWave([winner, other], Now, Ttl);
        var winningOffer = offers.Single(offer => offer.CourierUserId == winner);
        var otherOffer = offers.Single(offer => offer.CourierUserId == other);
        job.Accept(winningOffer.Id, winner, Now.AddSeconds(1)).IsSuccess.ShouldBeTrue();

        job.Accept(otherOffer.Id, other, Now.AddSeconds(2)).Error.Code.ShouldBe("OFFER_UNAVAILABLE");
        job.Status.ShouldBe(JobStatus.Assigned);
        job.CourierUserId.ShouldBe(winner);
    }

    [Fact]
    public void Cancel_revokes_pending_offers()
    {
        var job = OpenJob();
        var offers = job.StartWave([Ids.New(), Ids.New()], Now, Ttl);
        offers.Count.ShouldBe(2);

        job.Cancel(Now.AddSeconds(1));

        job.Status.ShouldBe(JobStatus.Canceled);
        foreach (var offer in offers)
            offer.Status.ToString().ShouldBe("Revoked");
    }

    [Fact]
    public void StartWave_increments_wave_and_sets_expiry()
    {
        var job = OpenJob();
        var first = job.StartWave([Ids.New()], Now, Ttl).ShouldHaveSingleItem();

        job.Wave.ShouldBe(1);
        first.Wave.ShouldBe(1);
        first.ExpiresAt.ShouldBe(Now + Ttl);

        var secondStart = Now + Ttl;
        job.ExpireOffers(secondStart);
        var second = job.StartWave([Ids.New()], secondStart, Ttl).ShouldHaveSingleItem();

        job.Wave.ShouldBe(2);
        second.Wave.ShouldBe(2);
        second.ExpiresAt.ShouldBe(secondStart + Ttl);
    }

    private static DeliveryJob OpenJob()
        => DeliveryJob.Open(Ids.New(), cashOrder: true, dueToman: 52000L, earnToman: 12000L, Now);

    [Theory]
    [InlineData(0, 12000L)]
    [InlineData(25, 9000L)]
    [InlineData(100, 0L)]
    public void New_job_uses_acceptance_rate_not_offer_preview(int rate, long net)
    {
        var job = DeliveryJob.Open(Ids.New(), true, 52000, 12000, Now, 12000);
        var courier = Ids.New();
        var offer = job.StartWave([courier], Now, Ttl).ShouldHaveSingleItem();
        job.OfferEarning(10m).ShouldBe(10800);
        job.Accept(offer.Id, courier, Now.AddSeconds(1)).IsSuccess.ShouldBeTrue();
        job.SnapshotCommission(rate);
        job.EarnToman.ShouldBe(net);
        job.CommissionRate.ShouldBe((decimal?)rate);
        job.CommissionToman.ShouldBe(12000 - net);
    }

    [Fact]
    public void Legacy_job_retains_original_earnings()
    {
        var job = OpenJob();
        var courier = Ids.New();
        var offer = job.StartWave([courier], Now, Ttl).ShouldHaveSingleItem();
        job.OfferEarning(100m).ShouldBe(12000);
        job.Accept(offer.Id, courier, Now.AddSeconds(1)).IsSuccess.ShouldBeTrue();
        job.SnapshotCommission(100m);
        job.EarnToman.ShouldBe(12000);
        job.CommissionRate.ShouldBeNull();
    }
}
