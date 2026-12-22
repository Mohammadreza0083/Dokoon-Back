using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Tests.Domain;

public sealed class CourierTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
    private static IndependentCourierRegistration Registration()
        => new("Test Courier", NationalId.Create("1234567891").Value, "  AB-\u06F1\u06F2  ", VehicleType.Car,
            Sheba.Create("IR890000000000000012344567").Value);

    [Fact]
    public void Independent_registration_is_pending_and_normalizes_the_plate()
    {
        var userId = Ids.New();
        var courier = Courier.RegisterIndependent(userId, Registration(), Now).Value;

        courier.UserId.ShouldBe(userId);
        courier.FleetId.ShouldBeNull();
        courier.Status.ShouldBe(CourierStatus.Pending);
        courier.VehicleType.ShouldBe(VehicleType.Car);
        courier.Plate.ShouldBe("AB-12");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pending_and_approved_couriers_cannot_reregister(bool approved)
    {
        var courier = Courier.RegisterIndependent(Ids.New(), Registration(), Now).Value;
        if (approved) courier.Approve(Now.AddDays(1)).IsSuccess.ShouldBeTrue();

        courier.Reregister(Registration(), Now.AddDays(2)).Error.Code.ShouldBe("ALREADY_REGISTERED");
    }

    [Fact]
    public void A_rejected_courier_can_reregister_under_the_same_id()
    {
        var courier = Courier.RegisterIndependent(Ids.New(), Registration(), Now).Value;
        var id = courier.Id;
        courier.Reject("Document unreadable", Now.AddDays(1)).IsSuccess.ShouldBeTrue();

        courier.Reregister(Registration() with { Plate = "AB-34" }, Now.AddDays(2)).IsSuccess.ShouldBeTrue();

        courier.Id.ShouldBe(id);
        courier.Status.ShouldBe(CourierStatus.Pending);
        courier.Plate.ShouldBe("AB-34");
    }

    [Theory]
    [InlineData(1, 4, false)]
    [InlineData(2, 4, true)]
    [InlineData(60, 20, true)]
    [InlineData(61, 4, false)]
    [InlineData(2, 3, false)]
    [InlineData(2, 21, false)]
    public void Name_and_plate_length_limits_are_inclusive(int name, int plate, bool valid)
        => Courier.RegisterIndependent(Ids.New(), Registration() with { Name = new string('N', name), Plate = new string('P', plate) }, Now)
            .IsSuccess.ShouldBe(valid);
    [Fact]
    public void Suspending_an_approved_courier_revokes_access_once()
    {
        var courier = Courier.RegisterIndependent(Ids.New(), Registration(), Now).Value;
        courier.Approve(Now).IsSuccess.ShouldBeTrue();

        courier.Suspend(Now).IsSuccess.ShouldBeTrue();
        courier.Suspend(Now).IsSuccess.ShouldBeTrue();

        courier.Status.ShouldBe(CourierStatus.Suspended);
        courier.DomainEvents.OfType<Dokoon.Modules.Onboarding.Contracts.CourierAccessRevoked>()
            .Single().UserId.ShouldBe(courier.UserId);
    }

    [Fact]
    public void A_pending_courier_cannot_be_promoted_by_suspension_or_reinstatement()
    {
        var courier = Courier.RegisterIndependent(Ids.New(), Registration(), Now).Value;

        courier.Suspend(Now).IsFailure.ShouldBeTrue();
        courier.Reinstate();

        courier.Status.ShouldBe(CourierStatus.Pending);
    }

}
