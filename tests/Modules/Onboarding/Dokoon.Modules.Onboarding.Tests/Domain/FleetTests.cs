using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Tests.Domain;

public sealed class FleetTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Adding_a_driver_creates_an_approved_active_courier_without_private_fields()
    {
        var fleet = NewFleet();
        var user = Ids.New();

        var driver = fleet.AddDriver(user, "Test Driver", VehicleType.Car, null, Now).Value;

        (driver.UserId, driver.FleetId, driver.VehicleType, driver.Status, driver.IsActiveInFleet)
            .ShouldBe((user, (Guid?)fleet.Id, VehicleType.Car, CourierStatus.Approved, true));
        driver.NationalId.ShouldBeNull();
        driver.Plate.ShouldBeNull();
        driver.Sheba.ShouldBeNull();
    }

    [Theory]
    [InlineData(false, "DRIVER_EXISTS")]
    [InlineData(true, "DRIVER_IN_OTHER_FLEET")]
    public void An_existing_fleet_driver_cannot_be_added_again(bool otherFleet, string error)
    {
        var fleet = NewFleet();
        var original = otherFleet ? NewFleet("Different Private Fleet") : fleet;
        var driver = original.AddDriver(Ids.New(), "Test Driver", VehicleType.Car, null, Now).Value;

        var result = fleet.AddDriver(driver.UserId, "Test Driver", VehicleType.Car, driver, Now);

        result.Error.Code.ShouldBe(error);
        result.Error.Message.ShouldNotContain("Different Private Fleet");
    }

    [Fact]
    public void A_pending_independent_courier_cannot_be_added()
    {
        var fleet = NewFleet();
        var driver = IndependentCourier();

        fleet.AddDriver(driver.UserId, "Test Driver", VehicleType.Car, driver, Now).Error.Code.ShouldBe("PHONE_IS_INDEPENDENT_COURIER");
    }

    [Fact]
    public void A_rejected_independent_courier_can_be_added()
    {
        var fleet = NewFleet();
        var courier = IndependentCourier();
        courier.Reject("Incomplete registration", Now).IsSuccess.ShouldBeTrue();

        var driver = fleet.AddDriver(courier.UserId, "Test Driver", VehicleType.Car, courier, Now).Value;

        driver.UserId.ShouldBe(courier.UserId);
        driver.FleetId.ShouldBe(fleet.Id);
        driver.Status.ShouldBe(CourierStatus.Approved);
        driver.IsActiveInFleet.ShouldBeTrue();
    }

    [Fact]
    public void A_suspended_fleet_cannot_add_a_driver()
    {
        var fleet = NewFleet();
        fleet.Suspend();

        fleet.AddDriver(Ids.New(), "Test Driver", VehicleType.Car, null, Now).Error.Code.ShouldBe("FLEET_SUSPENDED");
    }

    private static Courier IndependentCourier()
        => Courier.RegisterIndependent(Ids.New(), new IndependentCourierRegistration("Test Driver",
            NationalId.Create("1234567891").Value, "12\u062834567", VehicleType.Car,
            Sheba.Create("IR890000000000000012344567").Value), Now).Value;

    private static Fleet NewFleet(string name = "Test Fleet") => Fleet.Create(name, FleetType.Taxi, Ids.New(), Now).Value;

    [Fact]
    public void Commission_override_can_be_set_and_removed()
    {
        var fleet = NewFleet();
        fleet.CommissionRate.ShouldBeNull();
        fleet.ChangeCommission(0m, "test rate update").IsSuccess.ShouldBeTrue();
        fleet.CommissionRate.ShouldBe(0m);
        fleet.ChangeCommission(100m, "test rate update").IsSuccess.ShouldBeTrue();
        fleet.CommissionRate.ShouldBe(100m);
        fleet.ChangeCommission(null, "test rate reset").IsSuccess.ShouldBeTrue();
        fleet.CommissionRate.ShouldBeNull();
        fleet.ChangeCommission(100.01m, "test rate update").IsFailure.ShouldBeTrue();
    }
}
