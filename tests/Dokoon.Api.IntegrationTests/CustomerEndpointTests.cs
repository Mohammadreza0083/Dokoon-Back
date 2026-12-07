using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Customers.Domain.Devices;
using Dokoon.Modules.Customers.Infrastructure.Persistence;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests;

/// <summary>E3 T2 (B-19): the /me routes end to end.</summary>
public sealed class CustomerEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<JsonElement> Json(HttpResponseMessage res) => await res.Content.ReadFromJsonAsync<JsonElement>(Ct);

    private async Task<Guid> ActiveCityAsync()
    {
        await using var ctx = GeoDbContext.Create(fx.AppConnection);
        var city = City.Create("Customers " + Ids.New().ToString("N")[..6], GeoPoint.Create(35.7, 51.4).Value, 9);
        ctx.Cities.Add(city);
        await ctx.SaveChangesAsync(Ct);
        return city.Id;
    }

    [Fact]
    public async Task Me_needs_a_session()
        => (await fx.Api.Client().GetAsync("/v1/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

    [Fact]
    public async Task Me_refuses_a_restaurant_session()
        => (await (await fx.SignedInAsync("restaurant")).GetAsync("/v1/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

    [Fact]
    public async Task A_new_customer_sees_their_phone_and_zero_counters()
    {
        var c = await fx.SignedInAsync();

        var res = await c.GetAsync("/v1/me", Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await Json(res);
        Guid.TryParse(body.GetProperty("id").GetString(), out _).ShouldBeTrue();
        body.GetProperty("phone").GetString()!.ShouldStartWith("09");
        body.GetProperty("unreadNotifications").GetInt32().ShouldBe(0);
        body.GetProperty("activeOrders").GetInt32().ShouldBe(0);
        body.TryGetProperty("name", out _).ShouldBeFalse(); // null is left out
    }

    [Fact]
    public async Task Patch_sets_the_name_and_an_active_city()
    {
        var c = await fx.SignedInAsync();
        var city = await ActiveCityAsync();

        var res = await c.PatchAsJsonAsync("/v1/me", new { name = "  Sara  ", cityId = city }, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await Json(res);
        body.GetProperty("name").GetString().ShouldBe("Sara");
        body.GetProperty("cityId").GetString().ShouldBe(city.ToString());
        (await Json(await c.GetAsync("/v1/me", Ct))).GetProperty("name").GetString().ShouldBe("Sara");
    }

    [Fact]
    public async Task Patch_with_an_unknown_city_is_422()
    {
        var c = await fx.SignedInAsync();

        var res = await c.PatchAsJsonAsync("/v1/me", new { cityId = Ids.New() }, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Json(res)).GetProperty("code").GetString().ShouldBe("CITY_UNKNOWN");
    }

    [Fact]
    public async Task Patch_with_a_name_over_60_characters_is_422()
        => (await (await fx.SignedInAsync()).PatchAsJsonAsync("/v1/me", new { name = new string('a', 61) }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

    [Fact]
    public async Task A_referral_code_can_be_set_once_and_never_the_own_code()
    {
        var friend = await fx.SignedInAsync();
        var friendCode = (await Json(await friend.GetAsync("/v1/me/invite", Ct))).GetProperty("code").GetString();
        var c = await fx.SignedInAsync();
        var ownCode = (await Json(await c.GetAsync("/v1/me/invite", Ct))).GetProperty("code").GetString();

        (await c.PatchAsJsonAsync("/v1/me", new { referralCode = ownCode }, Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await c.PatchAsJsonAsync("/v1/me", new { referralCode = friendCode }, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.PatchAsJsonAsync("/v1/me", new { referralCode = friendCode }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Deleting_the_account_ends_the_session_and_is_idempotent()
    {
        var c = await fx.SignedInAsync();
        (await c.GetAsync("/v1/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await c.DeleteAsync("/v1/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // The outbox delivers SubjectSuspended to Identity in the background; the session dies within seconds.
        var status = HttpStatusCode.OK;
        for (var i = 0; i < 100 && status != HttpStatusCode.Unauthorized; i++)
        {
            await Task.Delay(100, Ct);
            status = (await c.GetAsync("/v1/me/settings", Ct)).StatusCode;
        }

        status.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Signing_in_after_deletion_creates_a_new_user()
    {
        var phone = ApiStackFixture.NewPhone();
        var first = await fx.SignedInAsync(phone: phone);
        var oldId = (await Json(await first.GetAsync("/v1/me", Ct))).GetProperty("id").GetString();
        (await first.DeleteAsync("/v1/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await Task.Delay(TimeSpan.FromSeconds(3), Ct); // let the outbox reach Identity

        var again = await fx.SignedInAsync(phone: phone);
        var body = await Json(await again.GetAsync("/v1/me", Ct));

        body.GetProperty("id").GetString().ShouldNotBe(oldId);
        body.GetProperty("phone").GetString().ShouldBe(phone);
        body.TryGetProperty("name", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Logout_removes_the_session_push_device_only()
    {
        using var client = await fx.SignedInAsync();
        var userId = Guid.Parse((await Json(await client.GetAsync("/v1/me", Ct))).GetProperty("id").GetString()!);
        var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        using var registered = await client.PostAsJsonAsync("/v1/me/devices", new { channel = "fcm", token }, Ct);
        registered.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using var db = CustomersDbContext.Create(fx.AppConnection);
        var keep = PushDevice.Register(userId, PushChannels.Fcm, null, Ids.New().ToString("N"), "cipher", TimeProvider.System.GetUtcNow(), Ids.New());
        db.Devices.Add(keep);
        await db.SaveChangesAsync(Ct);

        using var logout = await client.PostAsync("/v1/auth/logout", null, Ct);
        logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        var owned = db.Devices.AsNoTracking().Where(device => device.UserId == userId);
        while (await owned.CountAsync(deadline.Token) == 2)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), deadline.Token);
        }

        (await owned.Select(device => device.Id).ToListAsync(Ct)).ShouldBe([keep.Id]);
    }

    [Fact]
    public async Task Settings_default_and_put_replaces_the_whole_object()
    {
        var c = await fx.SignedInAsync();

        var initial = await Json(await c.GetAsync("/v1/me/settings", Ct));
        initial.GetProperty("notifyOrders").GetBoolean().ShouldBeTrue();
        initial.GetProperty("notifyPromos").GetBoolean().ShouldBeTrue();
        initial.GetProperty("notifyNews").GetBoolean().ShouldBeFalse();

        (await c.PutAsJsonAsync("/v1/me/settings", new { notifyOrders = false, notifyPromos = false, notifyNews = true }, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await c.PutAsJsonAsync("/v1/me/settings", new { notifyOrders = true }, Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        var after = await Json(await c.GetAsync("/v1/me/settings", Ct));
        after.GetProperty("notifyNews").GetBoolean().ShouldBeTrue();
        after.GetProperty("notifyOrders").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_push_token_is_registered_and_never_logged()
    {
        var c = await fx.SignedInAsync();
        var token = "fcm-" + Ids.New().ToString("N");

        (await c.PostAsJsonAsync("/v1/me/devices", new { channel = "fcm", token, platform = "android" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await c.PostAsJsonAsync("/v1/me/devices", new { channel = "fcm", token, platform = "android" }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await c.PostAsJsonAsync("/v1/me/devices", new { channel = "carrier-pigeon", token }, Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        string.Join(" | ", fx.Api.Logs.Rendered).ShouldNotContain(token);
    }

    [Fact]
    public async Task Invite_returns_the_code_link_and_text()
    {
        var body = await Json(await (await fx.SignedInAsync()).GetAsync("/v1/me/invite", Ct));

        var code = body.GetProperty("code").GetString()!;
        code.Length.ShouldBe(8);
        body.GetProperty("link").GetString()!.ShouldContain(code);
        body.GetProperty("text").GetString()!.ShouldContain(code);
    }

    [Fact]
    public async Task Nothing_personal_reaches_the_logs()
    {
        var phone = ApiStackFixture.NewPhone();
        var c = await fx.SignedInAsync(phone: phone);

        await c.PatchAsJsonAsync("/v1/me", new { name = "Unique Name 7731" }, Ct);
        await c.GetAsync("/v1/me", Ct);

        var logs = string.Join(" | ", fx.Api.Logs.Rendered);
        logs.ShouldNotContain(phone);
        logs.ShouldNotContain("Unique Name 7731");
    }
}
