using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Onboarding;

namespace Dokoon.Api.IntegrationTests.Catalog;

/// <summary>
/// E4 T4 (B-23): the restaurant panel's profile, open switch, weekly hours and settings. The restaurant
/// is always the one of the token's user, never an id from the client (owner decision 4).
/// </summary>
public sealed class RestaurantPanelTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly CatalogTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> Ok(Task<HttpResponseMessage> call)
    {
        var res = await call;
        res.StatusCode.ShouldBe(HttpStatusCode.OK, await res.Content.ReadAsStringAsync(Ct));
        return await CatalogTestData.Json(res, Ct);
    }

    private static async Task<string> Code(HttpResponseMessage res) => (await CatalogTestData.Json(res, Ct)).GetProperty("code").GetString()!;

    public static TheoryData<string, string> Routes => new()
    {
        { "GET", "/v1/r/me" }, { "PATCH", "/v1/r/me" }, { "PUT", "/v1/r/open" },
        { "GET", "/v1/r/hours" }, { "PUT", "/v1/r/hours" }, { "GET", "/v1/r/settings" }, { "PUT", "/v1/r/settings" },
        { "PUT", "/v1/r/courier-availability" },
    };

    private static HttpRequestMessage Call(string method, string path)
        => new(new HttpMethod(method), path) { Content = method == "GET" ? null : JsonContent.Create(new { }) };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Panel_routes_need_a_restaurant_session(string method, string path)
    {
        (await fx.Api.Client().SendAsync(Call(method, path), Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await (await fx.SignedInAsync()).SendAsync(Call(method, path), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task A_manager_without_a_restaurant_is_403(string method, string path)
        => (await (await fx.SignedInAsync("restaurant")).SendAsync(Call(method, path), Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

    [Fact]
    public async Task Accepting_current_terms_updates_only_the_authenticated_restaurants_profile()
    {
        await new OnboardingTestData(fx).PublishFixtureTermsAsync(Ct);
        var city = await _data.CityAsync(Ct);
        var (manager, restaurant) = await _data.ManagerAsync(city, Ct);
        using var client = manager;
        using var anonymous = fx.Api.Client();
        var publicTerms = await Ok(anonymous.GetAsync("/v1/content/partner-terms", Ct));
        var restaurantTerms = await Ok(anonymous.GetAsync("/v1/r/terms", Ct));
        JsonElement.DeepEquals(publicTerms, restaurantTerms).ShouldBeTrue();

        var version = restaurantTerms.GetProperty("version").GetString();
        (await Ok(client.GetAsync("/v1/r/me", Ct))).GetProperty("termsAccepted").GetBoolean().ShouldBeFalse();
        using var stale = await client.PostAsJsonAsync("/v1/r/terms/accept", new { version = "stale" }, Ct);
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Code(stale)).ShouldBe("TERMS_VERSION_MISMATCH");

        var profile = await Ok(client.PostAsJsonAsync("/v1/r/terms/accept", new { version }, Ct));
        profile.GetProperty("id").GetGuid().ShouldBe(restaurant.Id);
        profile.GetProperty("termsAccepted").GetBoolean().ShouldBeTrue();
        profile.GetProperty("termsVersion").GetString().ShouldBe(version);
        (await Ok(client.PostAsJsonAsync("/v1/r/terms/accept", new { version }, Ct)))
            .GetProperty("termsAccepted").GetBoolean().ShouldBeTrue();
    }

    // ----- /r/me

    [Fact]
    public async Task Me_shows_the_profile_with_the_phone_masked_and_no_sheba_yet()
    {
        var city = await _data.CityAsync(Ct);
        var phone = ApiStackFixture.NewPhone();
        var client = await fx.SignedInAsync("restaurant", phone);
        var r = await _data.RestaurantAsync(city, Ct, name: "Panel", manager: await _data.UserIdOfAsync(phone, Ct), configure: x => x.SetRating(4.4, 31));

        var me = await Ok(client.GetAsync("/v1/r/me", Ct));

        me.GetProperty("id").GetString().ShouldBe(r.Id.ToString());
        me.GetProperty("name").GetString().ShouldBe("Panel");
        me.GetProperty("phoneMasked").GetString().ShouldBe(phone[..4] + "***" + phone[^4..]);
        me.GetProperty("address").GetString().ShouldBe("Test street number 12");
        me.GetProperty("lat").GetDouble().ShouldBe(r.Lat, 1e-9);
        me.GetProperty("lng").GetDouble().ShouldBe(r.Lng, 1e-9);
        me.GetProperty("rating").GetDouble().ShouldBe(4.4);
        me.GetProperty("reviewCount").GetInt32().ShouldBe(31);
        me.GetProperty("open").GetBoolean().ShouldBeTrue();
        me.GetProperty("commissionPercent").GetDouble().ShouldBe(12);
        me.GetProperty("pendingShebaChange").GetBoolean().ShouldBeFalse();
        me.TryGetProperty("shebaMasked", out _).ShouldBeFalse();
        (await client.GetStringAsync("/v1/r/me", Ct)).ShouldNotContain(phone);
    }

    [Fact]
    public async Task A_pending_restaurant_can_already_use_the_panel()
    {
        var city = await _data.CityAsync(Ct);
        var phone = ApiStackFixture.NewPhone();
        var client = await fx.SignedInAsync("restaurant", phone);
        await _data.RestaurantAsync(city, Ct, manager: await _data.UserIdOfAsync(phone, Ct), active: false);

        (await client.GetAsync("/v1/r/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Each_manager_sees_only_their_own_restaurant()
    {
        var city = await _data.CityAsync(Ct);
        var (a, ra) = await _data.ManagerAsync(city, Ct);
        var (b, rb) = await _data.ManagerAsync(city, Ct);

        (await Ok(a.GetAsync("/v1/r/me", Ct))).GetProperty("id").GetString().ShouldBe(ra.Id.ToString());
        (await Ok(b.GetAsync("/v1/r/me", Ct))).GetProperty("id").GetString().ShouldBe(rb.Id.ToString());
    }

    [Fact]
    public async Task Patching_me_changes_name_address_and_location_inside_the_zone()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);
        var p = city.At(0.02, 0.03);

        var me = await Ok(client.PatchAsJsonAsync("/v1/r/me", new { name = "Renamed", address = "Another street 99", lat = p.Lat, lng = p.Lng }, Ct));

        me.GetProperty("name").GetString().ShouldBe("Renamed");
        me.GetProperty("address").GetString().ShouldBe("Another street 99");
        me.GetProperty("lat").GetDouble().ShouldBe(p.Lat, 1e-9);
        me.GetProperty("lng").GetDouble().ShouldBe(p.Lng, 1e-9);
    }

    [Fact]
    public async Task Patching_me_with_only_a_name_keeps_the_rest()
    {
        var city = await _data.CityAsync(Ct);
        var (client, r) = await _data.ManagerAsync(city, Ct);

        var me = await Ok(client.PatchAsJsonAsync("/v1/r/me", new { name = "Only name" }, Ct));

        me.GetProperty("address").GetString().ShouldBe("Test street number 12");
        me.GetProperty("lat").GetDouble().ShouldBe(r.Lat, 1e-9);
    }

    [Fact]
    public async Task Moving_outside_every_zone_is_out_of_zone()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);

        var res = await client.PatchAsJsonAsync("/v1/r/me", new { lat = -89.5, lng = 179.5 }, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Code(res)).ShouldBe("OUT_OF_ZONE");
    }

    public static TheoryData<object> InvalidPatches => new()
    {
        new { name = "A" },
        new { name = new string('x', 81) },
        new { address = "short" },
        new { lat = 35.7 },
        new { lng = 51.4 },
        new { lat = 95.0, lng = 51.4 },
    };

    [Theory]
    [MemberData(nameof(InvalidPatches))]
    public async Task Invalid_profile_changes_are_422(object body)
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);

        (await client.PatchAsJsonAsync("/v1/r/me", body, Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Own_courier_availability_requires_idempotency_and_is_saved_for_the_managed_restaurant()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);
        var payload = new { available = false };
        using var missingKey = await client.PutAsJsonAsync("/v1/r/courier-availability", payload, Ct);
        missingKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var invalidMode = new HttpRequestMessage(HttpMethod.Put, "/v1/r/courier-availability") { Content = JsonContent.Create(payload) };
        invalidMode.Headers.Add("Idempotency-Key", Dokoon.SharedKernel.Ids.New().ToString("N"));
        using var conflict = await client.SendAsync(invalidMode, Ct);
        conflict.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Code(conflict)).ShouldBe("INVALID_TRANSITION");

        await Ok(client.PutAsJsonAsync("/v1/r/settings", new
        {
            allowCash = true,
            allowExtras = true,
            etaMin = 25,
            etaMax = 40,
            deliveryProvider = "RESTAURANT",
            fallbackToLoghmechi = false,
            ownCourierFee = 25_000,
            ownCourierRadiusKm = 3,
        }, Ct));

        using var toggle = new HttpRequestMessage(HttpMethod.Put, "/v1/r/courier-availability") { Content = JsonContent.Create(payload) };
        toggle.Headers.Add("Idempotency-Key", Dokoon.SharedKernel.Ids.New().ToString("N"));
        var settings = await Ok(client.SendAsync(toggle, Ct));
        settings.GetProperty("deliveryProvider").GetString().ShouldBe("RESTAURANT");
        settings.GetProperty("fallbackToLoghmechi").GetBoolean().ShouldBeFalse();
        settings.GetProperty("ownCourierAvailableToday").GetBoolean().ShouldBeFalse();
        settings.GetProperty("ownCourierUnavailableUntil").GetDateTimeOffset().ShouldNotBe(default);
        var saved = await Ok(client.GetAsync("/v1/r/settings", Ct));
        saved.GetProperty("ownCourierUnavailableUntil").GetDateTimeOffset()
            .ShouldBe(settings.GetProperty("ownCourierUnavailableUntil").GetDateTimeOffset());
    }

    // ----- /r/open

    [Fact]
    public async Task The_open_switch_closes_the_restaurant_for_customers_and_back()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);
        var list = string.Create(CultureInfo.InvariantCulture, $"/v1/restaurants?lat={city.Center.Lat}&lng={city.Center.Lng}");

        (await Ok(client.PutAsJsonAsync("/v1/r/open", new { open = false }, Ct))).GetProperty("open").GetBoolean().ShouldBeFalse();
        (await Ok(client.GetAsync("/v1/r/me", Ct))).GetProperty("open").GetBoolean().ShouldBeFalse();
        (await Ok(fx.Api.Client().GetAsync(list, Ct))).GetProperty("items")[0].GetProperty("open").GetBoolean().ShouldBeFalse();

        (await Ok(client.PutAsJsonAsync("/v1/r/open", new { open = true }, Ct))).GetProperty("open").GetBoolean().ShouldBeTrue();
        (await Ok(fx.Api.Client().GetAsync(list, Ct))).GetProperty("items")[0].GetProperty("open").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task The_open_switch_does_not_touch_the_weekly_hours()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);
        var before = (await Ok(client.GetAsync("/v1/r/hours", Ct))).GetRawText();

        await Ok(client.PutAsJsonAsync("/v1/r/open", new { open = false }, Ct));

        (await Ok(client.GetAsync("/v1/r/hours", Ct))).GetRawText().ShouldBe(before);
    }

    [Fact]
    public async Task The_open_switch_needs_a_value()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);

        (await client.PutAsJsonAsync("/v1/r/open", new { }, Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    // ----- /r/hours

    private static object[] Week(Func<int, object> day) => Enumerable.Range(0, 7).Select(day).ToArray();

    [Fact]
    public async Task Hours_are_seven_days_from_saturday()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);

        var days = (await Ok(client.GetAsync("/v1/r/hours", Ct))).EnumerateArray().ToArray();

        days.Select(d => d.GetProperty("day").GetInt32()).ShouldBe([0, 1, 2, 3, 4, 5, 6]);
        days[0].GetProperty("open").GetBoolean().ShouldBeTrue();
        days[0].GetProperty("from").GetString().ShouldBe("00:00");
        days[0].GetProperty("to").GetString().ShouldBe("23:59");
    }

    [Fact]
    public async Task New_hours_are_saved_including_a_range_past_midnight_and_closed_days()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);
        var week = Week(d => d == 6 ? new { day = d, open = false } : (object)new { day = d, open = true, from = "18:00", to = "02:00" });

        (await client.PutAsJsonAsync("/v1/r/hours", week, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var days = (await Ok(client.GetAsync("/v1/r/hours", Ct))).EnumerateArray().ToArray();
        days[0].GetProperty("to").GetString().ShouldBe("02:00");
        days[6].GetProperty("open").GetBoolean().ShouldBeFalse();
        (!days[6].TryGetProperty("from", out var from) || from.ValueKind == JsonValueKind.Null).ShouldBeTrue();
    }

    public static TheoryData<object[]> InvalidWeeks => new()
    {
        Enumerable.Range(0, 6).Select(d => (object)new { day = d, open = false }).ToArray(),
        Enumerable.Range(0, 7).Select(d => (object)new { day = d == 6 ? 0 : d, open = false }).ToArray(),
        Enumerable.Range(0, 7).Select(d => (object)new { day = d, open = true }).ToArray(),
        Enumerable.Range(0, 7).Select(d => (object)new { day = d, open = true, from = "25:00", to = "10:00" }).ToArray(),
        Enumerable.Range(0, 7).Select(d => (object)new { day = d, open = true, from = "9:00", to = "10:00" }).ToArray(),
        Enumerable.Range(0, 7).Select(d => (object)new { day = d, open = true, from = "10:00", to = "10:00" }).ToArray(),
    };

    [Theory]
    [MemberData(nameof(InvalidWeeks))]
    public async Task Invalid_hours_are_422_hours_invalid(object[] week)
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);

        var res = await client.PutAsJsonAsync("/v1/r/hours", week, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Code(res)).ShouldBeOneOf("HOURS_INVALID", "VALIDATION_FAILED");
    }

    [Fact]
    public async Task Closing_every_day_makes_the_restaurant_closed_for_customers()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);

        await client.PutAsJsonAsync("/v1/r/hours", Week(d => new { day = d, open = false }), Ct);

        var card = (await Ok(fx.Api.Client().GetAsync(string.Create(CultureInfo.InvariantCulture, $"/v1/restaurants?lat={city.Center.Lat}&lng={city.Center.Lng}"), Ct))).GetProperty("items")[0];
        card.GetProperty("open").GetBoolean().ShouldBeFalse();
        (!card.TryGetProperty("opensNext", out var next) || next.ValueKind == JsonValueKind.Null).ShouldBeTrue();
    }

    // ----- /r/settings

    [Fact]
    public async Task Settings_show_the_read_only_accept_timeout()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);

        var s = await Ok(client.GetAsync("/v1/r/settings", Ct));

        (s.GetProperty("allowCash").GetBoolean(), s.GetProperty("allowExtras").GetBoolean()).ShouldBe((true, true));
        (s.GetProperty("etaMin").GetInt32(), s.GetProperty("etaMax").GetInt32()).ShouldBe((30, 45));
        s.GetProperty("acceptTimeoutSec").GetInt32().ShouldBe(600);
    }

    [Fact]
    public async Task Settings_default_to_Dokoon_courier()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);

        var settings = await Ok(client.GetAsync("/v1/r/settings", Ct));

        settings.GetProperty("defaultCourier").GetString().ShouldBe("loghmechi");
    }

    [Fact]
    public async Task Updating_settings_saves_own_as_the_default_courier()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);

        await Ok(client.PutAsJsonAsync("/v1/r/settings",
            new { allowCash = true, allowExtras = true, etaMin = 30, etaMax = 45, defaultCourier = "own" }, Ct));

        var saved = await Ok(client.GetAsync("/v1/r/settings", Ct));
        saved.GetProperty("defaultCourier").GetString().ShouldBe("own");
        saved.GetProperty("allowCash").GetBoolean().ShouldBeTrue();
        saved.GetProperty("etaMin").GetInt32().ShouldBe(30);
    }

    [Fact]
    public async Task Updating_settings_with_an_unknown_default_courier_returns_validation_failed()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);

        using var response = await client.PutAsJsonAsync("/v1/r/settings",
            new { allowCash = true, allowExtras = true, etaMin = 30, etaMax = 45, defaultCourier = "x" }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Code(response)).ShouldBe("VALIDATION_FAILED");
        var saved = await Ok(client.GetAsync("/v1/r/settings", Ct));
        saved.GetProperty("defaultCourier").GetString().ShouldBe("loghmechi");
    }

    [Fact]
    public async Task Settings_are_saved_and_the_accept_timeout_is_ignored()
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);

        (await client.PutAsJsonAsync("/v1/r/settings", new { allowCash = false, allowExtras = false, etaMin = 15, etaMax = 25, acceptTimeoutSec = 9999 }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var s = await Ok(client.GetAsync("/v1/r/settings", Ct));
        (s.GetProperty("allowCash").GetBoolean(), s.GetProperty("allowExtras").GetBoolean(), s.GetProperty("etaMin").GetInt32(), s.GetProperty("etaMax").GetInt32())
            .ShouldBe((false, false, 15, 25));
        s.GetProperty("acceptTimeoutSec").GetInt32().ShouldBe(600);

        var card = (await Ok(fx.Api.Client().GetAsync(string.Create(CultureInfo.InvariantCulture, $"/v1/restaurants?lat={city.Center.Lat}&lng={city.Center.Lng}"), Ct))).GetProperty("items")[0];
        (card.GetProperty("etaMin").GetInt32(), card.GetProperty("etaMax").GetInt32()).ShouldBe((15, 25));
    }

    [Theory]
    [InlineData(4, 30)]
    [InlineData(30, 121)]
    [InlineData(50, 40)]
    public async Task Invalid_eta_is_422_eta_invalid(int min, int max)
    {
        var city = await _data.CityAsync(Ct);
        var (client, _) = await _data.ManagerAsync(city, Ct);

        var res = await client.PutAsJsonAsync("/v1/r/settings", new { allowCash = true, allowExtras = true, etaMin = min, etaMax = max }, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Code(res)).ShouldBeOneOf("ETA_INVALID", "VALIDATION_FAILED");
    }
}
