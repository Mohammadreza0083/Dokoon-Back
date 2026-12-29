using Dokoon.Modules.Catalog.Domain.Restaurants;

namespace Dokoon.Modules.Catalog.Tests.Domain;

/// <summary>E4 T3/T4 (B-22, B-23): the restaurant aggregate.</summary>
public sealed class RestaurantTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero); // Monday 12:30 Tehran
    private static readonly Guid Manager = Ids.New();
    private static readonly Guid City = Ids.New();

    private static RestaurantDetails Details(string name = "Pizza Roma", string address = "Valiasr street 12")
        => new(name, "Italian", address, GeoPoint.Create(35.7, 51.4).Value, "02112345678");

    private static Restaurant New() => Restaurant.Create(Manager, Details(), City, 25_000, Now).Value;

    [Theory]
    [InlineData(0.0, 0, 4, 4.0)]
    [InlineData(3.4, 2, 5, 3.933333333333333)]
    public void New_stars_update_the_incremental_average_without_rounding(double rating, int count, int stars, double expected)
    {
        var restaurant = New();
        restaurant.SetRating(rating, count);

        restaurant.AddRating(stars);

        restaurant.Rating.ShouldBe(expected, 0.000001);
        restaurant.ReviewCount.ShouldBe(count + 1);
    }

    private static WeeklySchedule AllDay()
        => WeeklySchedule.Create(Enumerable.Range(0, 7).Select(d => new DayHours(d, true, new TimeOnly(0, 0), new TimeOnly(23, 59))).ToArray()).Value;

    private static Restaurant ActiveAndOpenAllDay()
    {
        var r = New();
        r.Activate();
        r.SetSchedule(AllDay());
        return r;
    }

    [Fact]
    public void A_new_restaurant_is_pending_with_safe_defaults()
    {
        var r = New();

        r.Id.ShouldNotBe(Guid.Empty);
        r.ManagerUserId.ShouldBe(Manager);
        r.Status.ShouldBe(RestaurantStatus.Pending);
        r.IsVisibleToCustomers.ShouldBeFalse();
        r.IsOpenSwitch.ShouldBeTrue();
        r.Schedule.Days.ShouldAllBe(d => !d.Open);
        (r.EtaMin, r.EtaMax).ShouldBe((30, 45));
        r.AllowCash.ShouldBeTrue();
        r.AllowExtras.ShouldBeTrue();
        r.CommissionPercent.ShouldBe(12m);
        r.DeliveryFee.ShouldBe(25_000);
        r.CityId.ShouldBe(City);
        r.CreatedAt.ShouldBe(Now);
    }

    [Theory]
    [InlineData(true, "loghmechi")]
    [InlineData(false, null)]
    public void Own_courier_unavailability_ends_at_Tehran_midnight(bool fallback, string? temporaryProvider)
    {
        var restaurant = New();
        restaurant.UpdateSettings(true, true, 30, 45, "own", fallback).IsSuccess.ShouldBeTrue();
        restaurant.SetOwnCourierAvailability(false, Now).IsSuccess.ShouldBeTrue();
        restaurant.SetOwnCourierAvailability(false, Now.AddMinutes(1)).IsSuccess.ShouldBeTrue();

        var audit = restaurant.DomainEvents.OfType<OwnCourierAvailabilityChanged>().ShouldHaveSingleItem();
        audit.ActorUserId.ShouldBe(Manager);
        audit.Available.ShouldBeFalse();
        var midnight = new DateTimeOffset(2026, 12, 7, 20, 30, 0, TimeSpan.Zero);
        restaurant.DefaultCourier.ShouldBe("own");
        restaurant.EffectiveCourierAt(midnight.AddTicks(-1)).ShouldBe(temporaryProvider);
        restaurant.OwnCourierUnavailableUntilAt(Now).ShouldBe(midnight);
        restaurant.EffectiveCourierAt(midnight).ShouldBe("own");
        restaurant.OwnCourierUnavailableUntilAt(midnight).ShouldBeNull();
    }

    [Fact]
    public void A_Dokoon_restaurant_cannot_toggle_its_own_courier()
    {
        var restaurant = New();

        restaurant.SetOwnCourierAvailability(false, Now).Error.Code.ShouldBe("INVALID_TRANSITION");
        restaurant.OwnCourierUnavailableUntilAt(Now).ShouldBeNull();
    }

    [Theory]
    [InlineData("A")]
    [InlineData("   ")]
    public void A_name_shorter_than_two_characters_is_refused(string name)
        => Restaurant.Create(Manager, Details(name: name), City, 0, Now).Error.Code.ShouldBe("NAME_INVALID");

    [Fact]
    public void A_name_longer_than_eighty_is_refused()
        => Restaurant.Create(Manager, Details(name: new string('x', 81)), City, 0, Now).Error.Code.ShouldBe("NAME_INVALID");

    [Fact]
    public void A_short_address_is_refused()
        => Restaurant.Create(Manager, Details(address: "short"), City, 0, Now).Error.Code.ShouldBe("ADDRESS_INVALID");

    [Fact]
    public void Texts_are_trimmed_and_the_search_text_is_normalized()
    {
        var r = Restaurant.Create(Manager, Details(name: "  PIZZA   Roma  "), City, 0, Now).Value;

        r.Name.ShouldBe("PIZZA   Roma");
        r.SearchText.ShouldContain("pizza roma");
    }

    [Fact]
    public void Only_an_active_restaurant_that_is_not_deleted_is_visible()
    {
        var r = New();
        r.Activate();
        r.IsVisibleToCustomers.ShouldBeTrue();

        r.Suspend();
        r.IsVisibleToCustomers.ShouldBeFalse();

        r.Activate();
        r.Delete(Now);
        r.IsVisibleToCustomers.ShouldBeFalse();
    }

    [Fact]
    public void Open_needs_visibility_the_switch_and_the_hours()
    {
        var r = ActiveAndOpenAllDay();
        r.IsOpenAt(Now).ShouldBeTrue();

        r.SetOpenSwitch(false);
        r.IsOpenAt(Now).ShouldBeFalse();

        r.SetOpenSwitch(true);
        r.Suspend();
        r.IsOpenAt(Now).ShouldBeFalse();
    }

    [Fact]
    public void A_pending_restaurant_is_never_open_for_customers()
    {
        var r = New();
        r.SetSchedule(AllDay());

        r.IsOpenAt(Now).ShouldBeFalse();
    }

    [Fact]
    public void Opens_next_is_null_while_open_and_set_when_closed_by_hours()
    {
        var r = ActiveAndOpenAllDay();
        r.OpensNextAfter(Now).ShouldBeNull();

        // Monday (day 2) 12:30 Tehran; open only from 18:00 every day.
        r.SetSchedule(WeeklySchedule.Create(Enumerable.Range(0, 7).Select(d => new DayHours(d, true, new TimeOnly(18, 0), new TimeOnly(23, 0))).ToArray()).Value);
        r.OpensNextAfter(Now).ShouldBe(new DateTimeOffset(2026, 12, 7, 18, 0, 0, TimeSpan.FromHours(3.5)));
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(20, 40)]
    [InlineData(120, 120)]
    public void Valid_eta_ranges_are_kept(int min, int max)
    {
        var r = New();

        r.UpdateSettings(false, false, min, max).IsSuccess.ShouldBeTrue();
        (r.EtaMin, r.EtaMax, r.AllowCash, r.AllowExtras).ShouldBe((min, max, false, false));
    }

    [Theory]
    [InlineData(4, 30)]
    [InlineData(30, 121)]
    [InlineData(50, 40)]
    public void Invalid_eta_ranges_are_eta_invalid_and_change_nothing(int min, int max)
    {
        var r = New();

        r.UpdateSettings(false, false, min, max).Error.Code.ShouldBe("ETA_INVALID");
        (r.EtaMin, r.EtaMax, r.AllowCash).ShouldBe((30, 45, true));
    }

    [Fact]
    public void Updating_the_profile_with_a_location_moves_the_city()
    {
        var r = New();
        var newCity = Ids.New();

        r.UpdateProfile("Pizza Roma 2", "Enghelab street 40", GeoPoint.Create(35.71, 51.41).Value, newCity).IsSuccess.ShouldBeTrue();

        (r.Name, r.AddressText, r.Lat, r.Lng, r.CityId).ShouldBe(("Pizza Roma 2", "Enghelab street 40", 35.71, 51.41, newCity));
    }

    [Fact]
    public void Updating_the_profile_without_a_location_keeps_it()
    {
        var r = New();

        r.UpdateProfile("Pizza Roma 2", "Enghelab street 40", null, null).IsSuccess.ShouldBeTrue();

        (r.Lat, r.Lng, r.CityId).ShouldBe((35.7, 51.4, City));
    }

    [Fact]
    public void Tags_are_lower_case_ascii_slugs_distinct_and_at_most_ten()
    {
        var r = New();

        r.SetTags(["Halal", "halal", "family-size"]).IsSuccess.ShouldBeTrue();
        r.Tags.ShouldBe(["halal", "family-size"], ignoreOrder: true);

        r.SetTags(Enumerable.Range(0, 11).Select(i => "t" + i)).IsFailure.ShouldBeTrue();
        r.SetTags(["no spaces"]).IsFailure.ShouldBeTrue();
        r.SetTags(["\u062D\u0644\u0627\u0644"]).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Commercial_terms_cannot_be_negative()
    {
        var r = New();

        r.SetCommercialTerms(-1, 0).IsFailure.ShouldBeTrue();
        r.SetCommercialTerms(0, -1).IsFailure.ShouldBeTrue();
        r.SetCommercialTerms(30_000, 150_000).IsSuccess.ShouldBeTrue();
        (r.DeliveryFee, r.MinOrder).ShouldBe((30_000L, 150_000L));
    }

    [Fact]
    public void Forced_closure_survives_toggling_the_switch_and_expires()
    {
        var restaurant = New();
        restaurant.Activate();
        restaurant.SetSchedule(WeeklySchedule.Create(Enumerable.Range(0, 7)
            .Select(day => new DayHours(day, true, TimeOnly.MinValue, new TimeOnly(23, 59))).ToArray()).Value);
        var until = Now.AddMinutes(15);

        restaurant.ForceClose(until, Now).IsSuccess.ShouldBeTrue();
        restaurant.SetOpenSwitch(false);
        restaurant.SetOpenSwitch(true);

        restaurant.IsOpenAt(Now).ShouldBeFalse();
        restaurant.OpensNextAfter(Now).ShouldBe(until);
        restaurant.IsOpenAt(until).ShouldBeTrue();
    }

    [Fact]
    public void Deleting_twice_keeps_the_first_time()
    {
        var r = New();
        r.Delete(Now);
        r.Delete(Now.AddHours(1));

        r.DeletedAt.ShouldBe(Now);
    }
}
