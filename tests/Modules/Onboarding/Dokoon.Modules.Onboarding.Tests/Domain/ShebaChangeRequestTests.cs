using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Tests.Domain;

public sealed class ShebaChangeRequestTests
{
    private const string Current = "IR890000000000000012344567";
    private const string NewAccount = "IR580000000000000098765432";
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(DocumentOwner.Restaurant)]
    [InlineData(DocumentOwner.Courier)]
    public void A_new_request_is_pending_with_no_decision(DocumentOwner kind)
    {
        var user = Ids.New();
        var request = ShebaChangeRequest.Request(user, kind, Current, NewAccount, false, Now).Value;

        (request.UserId, request.Kind, request.Status, request.RequestedAt)
            .ShouldBe((user, kind, ShebaChangeStatus.Pending, Now));
        request.DecidedAt.ShouldBeNull();
    }

    [Fact]
    public void An_equivalent_account_is_rejected_after_normalization()
        => ShebaChangeRequest.Request(Ids.New(), DocumentOwner.Restaurant, Current, Current[2..], false, Now)
            .Error.Code.ShouldBe("SHEBA_UNCHANGED");

    [Fact]
    public void A_second_pending_request_is_rejected()
    {
        var result = ShebaChangeRequest.Request(Ids.New(), DocumentOwner.Courier, Current, NewAccount, true, Now);

        result.Error.Code.ShouldBe("SHEBA_CHANGE_PENDING");
        result.Error.Kind.ShouldBe(ErrorKind.Conflict);
    }

    [Fact]
    public void Approving_the_request_updates_the_restaurant_account()
    {
        var user = Ids.New();
        var restaurant = RestaurantApplication.Submit(user, new RestaurantRegistration("Test Kitchen", "12 Test Street", 35.7, 51.4, Ids.New(), Sheba.Create(Current).Value, true), Now).Value;
        restaurant.Approve(Now).IsSuccess.ShouldBeTrue();
        var request = ShebaChangeRequest.Request(user, DocumentOwner.Restaurant, Current, NewAccount, false, Now).Value;
        var approvedAt = Now.AddHours(1);

        request.Approve(restaurant, Ids.New(), "A long enough reason", approvedAt).IsSuccess.ShouldBeTrue();

        restaurant.Sheba.ShouldBe(NewAccount);
        request.Status.ShouldBe(ShebaChangeStatus.Approved);
        request.DecidedAt.ShouldBe(approvedAt);
    }

    [Fact]
    public void Approving_the_request_updates_the_courier_account()
    {
        var user = Ids.New();
        var courier = Courier.RegisterIndependent(user,
            new IndependentCourierRegistration("Test Courier", NationalId.Create("1234567891").Value,
                "12\u062834567", VehicleType.Car, Sheba.Create(Current).Value), Now).Value;
        courier.Approve(Now).IsSuccess.ShouldBeTrue();
        var request = ShebaChangeRequest.Request(user, DocumentOwner.Courier, Current, NewAccount, false, Now).Value;

        request.Approve(courier, Ids.New(), "A long enough reason", Now.AddHours(1)).IsSuccess.ShouldBeTrue();

        courier.Sheba.ShouldBe(NewAccount);
        request.Status.ShouldBe(ShebaChangeStatus.Approved);
    }
}
