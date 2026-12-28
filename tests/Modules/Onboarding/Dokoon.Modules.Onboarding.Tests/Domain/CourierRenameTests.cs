using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Tests.Domain;

public sealed class CourierRenameTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_valid_name_is_trimmed()
    {
        var courier = NewCourier();

        var renamed = courier.Rename("  New Name  ");

        renamed.IsSuccess.ShouldBeTrue();
        courier.Name.ShouldBe("New Name");
    }

    [Fact]
    public void An_invalid_name_returns_a_validation_error_instead_of_throwing()
    {
        var courier = NewCourier();

        var renamed = courier.Rename(" ");

        renamed.Error.Kind.ShouldBe(ErrorKind.Validation);
        renamed.Error.Code.ShouldBe("VALIDATION_FAILED");
    }

    private static Courier NewCourier()
        => Courier.RegisterIndependent(Ids.New(), new IndependentCourierRegistration("Test Driver",
            NationalId.Create("1234567891").Value, "12345678", VehicleType.Motorcycle,
            Sheba.Create("IR890000000000000012344567").Value), Now).Value;
}
