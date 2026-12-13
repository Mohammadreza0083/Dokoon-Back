using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Dispatch.Tests.Jobs;

public sealed class DeliveryStageTests
{
    private const long Due = 52_000;
    private const long Earn = 20_000;

    private readonly FakeTimeProvider _clock = new();
    private readonly Guid _courierId = Ids.New();
    private readonly Guid[] _lines = [Ids.New(), Ids.New()];

    [Fact]
    public void Assigned_job_advances_through_pickup_to_delivery()
    {
        var job = AssignedJob();
        job.Stage.ShouldBe(DeliveryStage.ToRest);

        Advance(job, DeliveryStage.Pickup).IsSuccess.ShouldBeTrue();
        job.Stage.ShouldBe(DeliveryStage.Pickup);
        Advance(job, DeliveryStage.ToCust).IsSuccess.ShouldBeTrue();
        job.Stage.ShouldBe(DeliveryStage.ToCust);
        Advance(job, DeliveryStage.Handover, "ON_THE_WAY").IsSuccess.ShouldBeTrue();
        job.Stage.ShouldBe(DeliveryStage.Handover);

        var delivered = job.Deliver(_courierId, Due, NextInstant());

        delivered.IsSuccess.ShouldBeTrue();
        delivered.Value.Earn.ShouldBe(Earn);
        job.Status.ShouldBe(JobStatus.Delivered);
    }

    [Fact]
    public void Skipping_pickup_returns_STAGE_INVALID()
    {
        var job = AssignedJob();

        Advance(job, DeliveryStage.ToCust).Error.Code.ShouldBe("STAGE_INVALID");
        job.Stage.ShouldBe(DeliveryStage.ToRest);
    }

    [Fact]
    public void Repeating_pickup_succeeds_without_changing_the_job()
    {
        var job = AssignedJob();
        Advance(job, DeliveryStage.Pickup).IsSuccess.ShouldBeTrue();
        job.ClearDomainEvents();

        Advance(job, DeliveryStage.Pickup).IsSuccess.ShouldBeTrue();

        job.Stage.ShouldBe(DeliveryStage.Pickup);
        job.Status.ShouldBe(JobStatus.Assigned);
        job.CourierUserId.ShouldBe(_courierId);
        job.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Leaving_for_the_customer_while_preparing_returns_ORDER_NOT_READY()
    {
        var job = AtPickup();

        Advance(job, DeliveryStage.ToCust, "PREPARING").Error.Code.ShouldBe("ORDER_NOT_READY");
        job.Stage.ShouldBe(DeliveryStage.Pickup);
    }

    [Fact]
    public void Leaving_with_an_incomplete_checklist_returns_CHECKLIST_INCOMPLETE()
    {
        var job = AtPickup();

        var result = job.Advance(DeliveryStage.ToCust, [_lines[0]], _lines, "READY", NextInstant());

        result.Error.Code.ShouldBe("CHECKLIST_INCOMPLETE");
        job.Stage.ShouldBe(DeliveryStage.Pickup);
    }

    [Fact]
    public void Withdrawing_after_pickup_returns_WITHDRAW_NOT_ALLOWED()
    {
        var job = AtPickup();
        Advance(job, DeliveryStage.ToCust).IsSuccess.ShouldBeTrue();

        var result = job.Withdraw(_courierId, "Courier breakdown", NextInstant());

        result.Error.Code.ShouldBe("WITHDRAW_NOT_ALLOWED");
        job.Stage.ShouldBe(DeliveryStage.ToCust);
        job.CourierUserId.ShouldBe(_courierId);
    }

    [Fact]
    public void Collecting_52000_on_a_52000_cash_order_has_no_mismatch()
    {
        var job = AtHandover();

        var result = job.Deliver(_courierId, 52_000, NextInstant());

        result.IsSuccess.ShouldBeTrue();
        result.Value.CashMismatch.ShouldBeFalse();
    }

    [Fact]
    public void Collecting_50000_on_a_52000_cash_order_has_a_mismatch()
    {
        var job = AtHandover();

        var result = job.Deliver(_courierId, 50_000, NextInstant());

        result.IsSuccess.ShouldBeTrue();
        result.Value.CashMismatch.ShouldBeTrue();
    }

    [Fact]
    public void Delivering_a_cash_order_without_an_amount_returns_CASH_REQUIRED()
    {
        var job = AtHandover();

        var result = job.Deliver(_courierId, null, NextInstant());

        result.Error.Code.ShouldBe("CASH_REQUIRED");
        job.Status.ShouldBe(JobStatus.Assigned);
        job.Stage.ShouldBe(DeliveryStage.Handover);
    }

    private DeliveryJob AssignedJob()
    {
        var job = DeliveryJob.Open(Ids.New(), true, Due, Earn, _clock.GetUtcNow());
        job.MirrorOrderStatus("READY");
        var offer = job.StartWave([_courierId], NextInstant(), TimeSpan.FromMinutes(3)).Single();
        job.Accept(offer.Id, _courierId, NextInstant()).IsSuccess.ShouldBeTrue();
        return job;
    }

    private DeliveryJob AtPickup()
    {
        var job = AssignedJob();
        Advance(job, DeliveryStage.Pickup).IsSuccess.ShouldBeTrue();
        return job;
    }

    private DeliveryJob AtHandover()
    {
        var job = AtPickup();
        Advance(job, DeliveryStage.ToCust).IsSuccess.ShouldBeTrue();
        Advance(job, DeliveryStage.Handover, "ON_THE_WAY").IsSuccess.ShouldBeTrue();
        return job;
    }

    private Result Advance(DeliveryJob job, DeliveryStage stage, string orderStatus = "READY")
        => job.Advance(stage, stage == DeliveryStage.ToCust ? _lines : [], _lines, orderStatus, NextInstant());

    private DateTimeOffset NextInstant()
    {
        _clock.Advance(TimeSpan.FromSeconds(1));
        return _clock.GetUtcNow();
    }
}
