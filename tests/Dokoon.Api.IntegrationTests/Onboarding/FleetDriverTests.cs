using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Onboarding;

public sealed class FleetDriverTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly OnboardingTestData _data = new(fx);

    [Fact]
    public async Task Deactivation_revokes_only_the_courier_session()
    {
        using var manager = await ManagerAsync();
        var phone = ApiStackFixture.NewPhone();
        var localizedPhone = new string(phone.Select(digit => (char)('\u06F0' + (digit - '0'))).ToArray());
        var id = await AddDriverAsync(manager, $" {localizedPhone} ");
        var (newCourier, signedIn) = await _data.CourierSignInAsync(phone, Ct);
        using var courier = newCourier;
        signedIn.GetProperty("status").GetString().ShouldBe("approved");
        using var me = await courier.GetAsync("/v1/c/me", Ct);
        (await OnboardingTestData.JsonAsync(me, HttpStatusCode.OK, Ct)).GetProperty("docs").GetArrayLength().ShouldBe(0);

        // The sign-in resend budget is shared by phone across apps.
        await _data.ResetOtpResendWindowAsync(phone, Ct);
        using var customer = await fx.SignedInAsync(phone: phone);
        using var changed = await manager.PatchAsJsonAsync($"/v1/f/drivers/{id}", new { active = false }, Ct);
        var driver = await OnboardingTestData.JsonAsync(changed, HttpStatusCode.OK, Ct);
        AssertDriver(driver, phone).ShouldBe(id);
        driver.GetProperty("active").GetBoolean().ShouldBeFalse();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var tick = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        try
        {
            while (await tick.WaitForNextTickAsync(timeout.Token))
            {
                using var current = await courier.GetAsync("/v1/c/me", timeout.Token);
                if (current.StatusCode != HttpStatusCode.Unauthorized)
                {
                    current.StatusCode.ShouldBe(HttpStatusCode.OK);
                    continue;
                }
                using var ownProfile = await customer.GetAsync("/v1/me", Ct);
                ownProfile.StatusCode.ShouldBe(HttpStatusCode.OK);
                return;
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !Ct.IsCancellationRequested)
        {
            // Report the polling deadline as an assertion below.
        }
        Assert.Fail("Courier session was not revoked within 15 s.");
    }

    [Fact]
    public async Task A_different_fleet_cannot_see_or_update_the_driver()
    {
        using var first = await ManagerAsync();
        using var second = await ManagerAsync();
        var driver = await AddDriverAsync(first, ApiStackFixture.NewPhone());

        using var response = await second.PatchAsJsonAsync($"/v1/f/drivers/{driver}", new { active = false }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_courier_session_cannot_access_the_fleet_panel()
    {
        var (session, _) = await _data.CourierSignInAsync(ApiStackFixture.NewPhone(), Ct);
        using var courier = session;

        // Present the courier session as bearer so the fleet cookie selector cannot hide the wrong audience.
        var cookie = courier.DefaultRequestHeaders.GetValues("Cookie").Single();
        using var client = fx.Api.Client();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cookie.Split(';')[0].Split('=', 2)[1]);

        using var response = await client.GetAsync("/v1/f/me", Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Fleet_drivers_have_no_document_types_and_cannot_upload_a_document()
    {
        var docTypes = await _data.CourierDocTypesAsync(Ct);
        using var manager = await ManagerAsync();
        var phone = ApiStackFixture.NewPhone();
        await AddDriverAsync(manager, phone);
        var (session, _) = await _data.CourierSignInAsync(phone, Ct);
        using var driver = session;

        using var list = await driver.GetAsync("/v1/c/doc-types", Ct);
        (await OnboardingTestData.JsonAsync(list, HttpStatusCode.OK, Ct)).GetArrayLength().ShouldBe(0);

        using var photo = OnboardingTestData.Photo();
        using var upload = await driver.PostAsync($"/v1/c/documents/{docTypes[0]}", photo, Ct);
        (await OnboardingTestData.JsonAsync(upload, HttpStatusCode.Forbidden, Ct)).GetProperty("code").GetString()
            .ShouldBe("FLEET_DRIVER_NO_DOCUMENTS");
    }

    [Fact]
    public async Task Suspended_fleet_managers_can_read_but_cannot_write_and_their_drivers_cannot_work()
    {
        var phone = ApiStackFixture.NewPhone();
        using var manager = await ManagerAsync(suspended: true, driverPhone: phone);
        using var driver = fx.Api.Client();
        using var otp = await driver.PostAsJsonAsync("/v1/c/auth/otp", new { phone }, Ct);
        otp.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var verification = await driver.PostAsJsonAsync("/v1/c/auth/verify", new { phone, code = ApiStackFixture.Code }, Ct);
        var signIn = await OnboardingTestData.JsonAsync(verification, HttpStatusCode.OK, Ct);
        signIn.GetProperty("status").GetString().ShouldBe("suspended");
        var userId = await new CatalogTestData(fx).UserIdOfAsync(phone, Ct);
        await using var scope = fx.Api.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<ICourierDirectory>().CanWorkAsync(userId, Ct)).ShouldBeFalse();

        using var profile = await manager.GetAsync("/v1/f/me", Ct);
        (await OnboardingTestData.JsonAsync(profile, HttpStatusCode.OK, Ct)).GetProperty("status").GetString().ShouldBe("suspended");
        using var list = await manager.GetAsync("/v1/f/drivers", Ct);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);

        await using var context = OnboardingDbContext.Create(fx.AppConnection);
        var id = await context.Set<Courier>().Where(row => row.UserId == userId).Select(row => row.Id).SingleAsync(Ct);
        using var added = await manager.PostAsJsonAsync("/v1/f/drivers", new { name = "Another Driver", phone = ApiStackFixture.NewPhone() }, Ct);
        using var changed = await manager.PatchAsJsonAsync($"/v1/f/drivers/{id}", new { active = false }, Ct);

        foreach (var response in new[] { added, changed })
            (await OnboardingTestData.JsonAsync(response, HttpStatusCode.Conflict, Ct)).GetProperty("code").GetString().ShouldBe("FLEET_SUSPENDED");
    }

    private async Task<HttpClient> ManagerAsync(bool suspended = false, string? driverPhone = null)
    {
        var phone = ApiStackFixture.NewPhone();
        using var existing = await fx.SignedInAsync(phone: phone);
        await _data.ResetOtpResendWindowAsync(phone, Ct);
        var managerId = await new CatalogTestData(fx).UserIdOfAsync(phone, Ct);
        await using var context = OnboardingDbContext.Create(fx.AppConnection);
        var now = TimeProvider.System.GetUtcNow();
        var fleet = Fleet.Create("Test Fleet", FleetType.Taxi, managerId, now).Value;
        if (driverPhone is not null)
        {
            using var existingDriver = await fx.SignedInAsync(phone: driverPhone);
            await _data.ResetOtpResendWindowAsync(driverPhone, Ct);
            var userId = await new CatalogTestData(fx).UserIdOfAsync(driverPhone, Ct);
            context.Set<Courier>().Add(fleet.AddDriver(userId, "Test Driver", VehicleType.Car, null, 0, now).Value);
        }
        if (suspended) fleet.Suspend();
        context.Set<Fleet>().Add(fleet);
        await context.SaveChangesAsync(Ct);

        var manager = fx.Api.Client();
        using var request = await manager.PostAsJsonAsync("/v1/f/auth/otp/request", new { phone }, Ct);
        request.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var signIn = await manager.PostAsJsonAsync("/v1/f/auth/otp/verify", new { phone, code = ApiStackFixture.Code }, Ct);
        var body = await OnboardingTestData.JsonAsync(signIn, HttpStatusCode.OK, Ct);
        body.GetProperty("fleet").GetProperty("status").GetString().ShouldBe(suspended ? "suspended" : "active");
        manager.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
        return manager;
    }

    private static async Task<Guid> AddDriverAsync(HttpClient manager, string phone)
    {
        using var response = await manager.PostAsJsonAsync("/v1/f/drivers", new { name = "Test Driver", phone, vehicleType = "car" }, Ct);
        var body = await OnboardingTestData.JsonAsync(response, HttpStatusCode.Created, Ct);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldNotContain(PhoneNumber.Create(phone).Value.Value);
        body.GetProperty("active").GetBoolean().ShouldBeTrue();
        return AssertDriver(body, phone);
    }

    private static Guid AssertDriver(JsonElement body, string phone)
    {
        var canonical = PhoneNumber.Create(phone).Value;
        body.GetProperty("phoneMasked").GetString().ShouldBe(canonical.ToString());
        body.GetProperty("name").GetString().ShouldBe("Test Driver");
        body.GetProperty("vehicleType").GetString().ShouldBe("car");
        body.GetProperty("addedAt").GetDateTimeOffset().ShouldNotBe(default);
        return body.GetProperty("id").GetGuid();
    }
}
