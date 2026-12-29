using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Tests.Domain;

public sealed class RestaurantApplicationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void First_submission_is_pending_and_publishes_the_catalog_details()
    {
        var manager = Ids.New();
        var registration = Registration();
        var application = RestaurantApplication.Submit(manager, registration, Now).Value;

        application.ManagerUserId.ShouldBe(manager);
        application.Status.ShouldBe(RestaurantApplicationStatus.Pending);
        var submitted = application.DomainEvents.OfType<RestaurantApplicationSubmitted>().ShouldHaveSingleItem();
        (submitted.UserId, submitted.Name, submitted.AddressText, submitted.Lat, submitted.Lng, submitted.CityId, submitted.AllowCash)
            .ShouldBe((manager, registration.Name, registration.AddressText, registration.Lat, registration.Lng, registration.CityId, registration.AllowCash));
    }

    [Fact]
    public void Resubmitting_after_rejection_reuses_the_row_and_clears_the_reason()
    {
        var registration = Registration();
        var application = RestaurantApplication.Submit(Ids.New(), registration, Now).Value;
        var id = application.Id;
        application.Reject("Blurred license", Now.AddDays(1)).IsSuccess.ShouldBeTrue();

        application.Resubmit(registration with { Name = "New Kitchen" }, Now.AddDays(2)).IsSuccess.ShouldBeTrue();

        application.Id.ShouldBe(id);
        application.Name.ShouldBe("New Kitchen");
        application.Status.ShouldBe(RestaurantApplicationStatus.Pending);
        application.RejectReason.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pending_or_active_application_cannot_be_submitted_again(bool active)
    {
        var registration = Registration();
        var application = RestaurantApplication.Submit(Ids.New(), registration, Now).Value;
        if (active) application.Approve(Now.AddDays(1)).IsSuccess.ShouldBeTrue();

        var result = application.Resubmit(registration, Now.AddDays(2));

        result.Error.Code.ShouldBe("ALREADY_REGISTERED");
        result.Error.Kind.ShouldBe(ErrorKind.Conflict);
    }

    [Theory]
    [InlineData(2, 8, true)]
    [InlineData(80, 300, true)]
    [InlineData(1, 8, false)]
    [InlineData(81, 8, false)]
    [InlineData(2, 7, false)]
    [InlineData(2, 301, false)]
    public void Name_and_address_limits_are_inclusive(int nameLength, int addressLength, bool valid)
    {
        var registration = Registration() with { Name = new string('N', nameLength), AddressText = new string('A', addressLength) };

        RestaurantApplication.Submit(Ids.New(), registration, Now).IsSuccess.ShouldBe(valid);
    }

    [Fact]
    public void Own_courier_settings_are_snapshotted_and_sent_to_catalog_then_replaced_on_resubmission()
    {
        var registration = Registration() with { DeliveryProvider = "RESTAURANT", OwnCourierFee = 20_000L, OwnCourierRadiusKm = 5 };
        var application = RestaurantApplication.Submit(Ids.New(), registration, Now).Value;
        (application.DeliveryProvider, application.OwnCourierFee, application.OwnCourierRadiusKm)
            .ShouldBe((registration.DeliveryProvider, registration.OwnCourierFee, registration.OwnCourierRadiusKm));
        var submitted = application.DomainEvents.OfType<RestaurantApplicationSubmitted>().ShouldHaveSingleItem();
        (submitted.DeliveryProvider, submitted.OwnCourierFee, submitted.OwnCourierRadiusKm)
            .ShouldBe((registration.DeliveryProvider, registration.OwnCourierFee, registration.OwnCourierRadiusKm));
        application.Reject("Fixture", Now.AddDays(1)).IsSuccess.ShouldBeTrue();
        application.Resubmit(Registration() with { DeliveryProvider = "LOGHMECHI" }, Now.AddDays(2)).IsSuccess.ShouldBeTrue();
        application.DeliveryProvider.ShouldBe("LOGHMECHI");
        application.OwnCourierFee.ShouldBeNull();
        application.OwnCourierRadiusKm.ShouldBeNull();
        application.DomainEvents.OfType<RestaurantApplicationSubmitted>().Last().DeliveryProvider.ShouldBe("LOGHMECHI");
    }

    private static RestaurantRegistration Registration()
        => new("Test Kitchen", "12 Test Street", 35.7, 51.4, Ids.New(), Sheba.Create("IR890000000000000012344567").Value, true);
}
