using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Tests.Domain;

public sealed class CourierTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
    private static IndependentCourierRegistration Registration()
        => new("Test Courier", NationalId.Create("1234567891").Value, " \u06F1\u06F2 \u0628 \u06F3\u06F4\u06F5-67 ", VehicleType.Car,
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
        courier.Plate.ShouldBe("12\u062834567");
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

        courier.Reregister(Registration() with { Plate = "98\u062F76554" }, Now.AddDays(2)).IsSuccess.ShouldBeTrue();

        courier.Id.ShouldBe(id);
        courier.Status.ShouldBe(CourierStatus.Pending);
        courier.Plate.ShouldBe("98\u062F76554");
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public void Name_length_limits_are_inclusive(int name, bool valid)
        => Courier.RegisterIndependent(Ids.New(), Registration() with { Name = new string('N', name) }, Now)
            .IsSuccess.ShouldBe(valid);

    [Theory]
    [InlineData(VehicleType.Motorcycle, "123 45678", "12345678")]
    [InlineData(VehicleType.Motorcycle, "\u06F1\u06F2\u06F3-\u06F4\u06F5\u06F6\u06F7\u06F8", "12345678")]
    [InlineData(VehicleType.Motorcycle, "1234567", null)]
    [InlineData(VehicleType.Motorcycle, "123456789", null)]
    [InlineData(VehicleType.Motorcycle, "12\u062834567", null)]
    [InlineData(VehicleType.Car, "12 \u0628 345 67", "12\u062834567")]
    [InlineData(VehicleType.Car, "12\u0627\u0644\u064134567", "12\u0627\u0644\u064134567")]
    [InlineData(VehicleType.Car, "12\u064A34567", "12\u06CC34567")]
    [InlineData(VehicleType.Car, "12B34567", null)]
    [InlineData(VehicleType.Car, "12345678", null)]
    [InlineData(VehicleType.Car, "1\u0628234567", null)]
    [InlineData(VehicleType.Car, "", null)]
    public void The_plate_must_be_an_iranian_plate_of_the_vehicle(VehicleType vehicle, string plate, string? stored)
    {
        var result = Courier.RegisterIndependent(Ids.New(), Registration() with { VehicleType = vehicle, Plate = plate }, Now);

        result.IsSuccess.ShouldBe(stored is not null);
        if (stored is not null) result.Value.Plate.ShouldBe(stored);
        else ((IReadOnlyDictionary<string, string[]>)result.Error.Details!["fields"]!).Keys.ShouldBe(["plate"]);
    }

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
