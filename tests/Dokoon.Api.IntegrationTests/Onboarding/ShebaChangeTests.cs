using System.Net;
using System.Net.Http.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Onboarding;

public sealed class ShebaChangeTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string NewAccount = "IR580000000000000098765432";
    private const string InvalidAccount = "IR580000000000000098765433";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly OnboardingTestData _data = new(fx);

    [Theory]
    [InlineData("/v1/r/me/sheba-change", true)]
    [InlineData("/v1/c/sheba-change", false)]
    public async Task Fresh_account_otp_creates_one_pending_request(string path, bool restaurant)
    {
        using var client = await PartnerAsync(restaurant, ApiStackFixture.NewPhone());

        using var sent = await client.PostAsync(path + "/otp", null, Ct);
        var challenge = await OnboardingTestData.JsonAsync(sent, HttpStatusCode.OK, Ct);
        challenge.GetProperty("resendAfterSec").GetInt32().ShouldBeGreaterThan(0);
        challenge.GetProperty("codeLength").GetInt32().ShouldBe(ApiStackFixture.Code.Length);
        using var submitted = await client.PostAsJsonAsync(path, new { sheba = NewAccount, otpCode = ApiStackFixture.Code }, Ct);
        await ProtectedResponseAsync(submitted, HttpStatusCode.Accepted);

        using var duplicate = await client.PostAsJsonAsync(path, new { sheba = NewAccount, otpCode = ApiStackFixture.Code }, Ct);
        await ProblemAsync(duplicate, HttpStatusCode.Conflict, "SHEBA_CHANGE_PENDING");

        if (restaurant)
        {
            using var profile = await client.GetAsync("/v1/r/me", Ct);
            var me = await OnboardingTestData.JsonAsync(profile, HttpStatusCode.OK, Ct);
            me.GetProperty("pendingShebaChange").GetBoolean().ShouldBeTrue();
            me.GetProperty("shebaMasked").GetString().ShouldBe(OnboardingTestData.MaskedSheba);
        }

        var log = string.Join("\n", fx.Api.Logs.Events.Select(entry => entry.RenderMessage() + " " + string.Join(' ', entry.Properties.Values)));
        log.ShouldNotContain(NewAccount);
        log.ShouldNotContain(OnboardingTestData.ValidSheba);
    }

    [Theory]
    [InlineData("/v1/r/me/sheba-change", true)]
    [InlineData("/v1/c/sheba-change", false)]
    public async Task Invalid_sheba_does_not_consume_the_otp(string path, bool restaurant)
    {
        using var client = await PartnerAsync(restaurant, ApiStackFixture.NewPhone());
        using var sent = await client.PostAsync(path + "/otp", null, Ct);
        sent.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var invalid = await client.PostAsJsonAsync(path, new { sheba = InvalidAccount, otpCode = ApiStackFixture.Code }, Ct);
        await ProblemAsync(invalid, HttpStatusCode.UnprocessableEntity, "SHEBA_INVALID");

        using var valid = await client.PostAsJsonAsync(path, new { sheba = NewAccount, otpCode = ApiStackFixture.Code }, Ct);
        await ProtectedResponseAsync(valid, HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task An_unconsumed_login_code_cannot_confirm_a_sheba_change()
    {
        var phone = ApiStackFixture.NewPhone();
        using var client = await PartnerAsync(true, phone);
        await _data.ResetOtpResendWindowAsync(phone, Ct);
        using var signInOtp = await client.PostAsJsonAsync("/v1/r/auth/otp/request", new { phone }, Ct);
        signInOtp.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await client.PostAsJsonAsync("/v1/r/me/sheba-change", new { sheba = NewAccount, otpCode = ApiStackFixture.Code }, Ct);
        await ProblemAsync(response, HttpStatusCode.UnprocessableEntity, "OTP_INVALID");
    }

    [Fact]
    public async Task A_step_up_code_is_bound_to_the_account_that_requested_it()
    {
        using var first = await PartnerAsync(true, ApiStackFixture.NewPhone());
        using var second = await PartnerAsync(true, ApiStackFixture.NewPhone());
        const string path = "/v1/r/me/sheba-change";
        using var sent = await first.PostAsync(path + "/otp", null, Ct);
        sent.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var wrongAccount = await second.PostAsJsonAsync(path, new { sheba = NewAccount, otpCode = ApiStackFixture.Code }, Ct);
        await ProblemAsync(wrongAccount, HttpStatusCode.UnprocessableEntity, "OTP_INVALID");
        using var correctAccount = await first.PostAsJsonAsync(path, new { sheba = NewAccount, otpCode = ApiStackFixture.Code }, Ct);
        await ProtectedResponseAsync(correctAccount, HttpStatusCode.Accepted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Fleet_drivers_cannot_request_a_sheba_change(bool otp)
    {
        var phone = ApiStackFixture.NewPhone();
        var (session, _) = await _data.CourierSignInAsync(phone, Ct);
        using var courier = session;
        var userId = await new CatalogTestData(fx).UserIdOfAsync(phone, Ct);
        var now = TimeProvider.System.GetUtcNow();
        await using (var context = OnboardingDbContext.Create(fx.AppConnection))
        {
            var managerPhone = ApiStackFixture.NewPhone();
            using var manager = await fx.SignedInAsync(phone: managerPhone);
            var managerId = await new CatalogTestData(fx).UserIdOfAsync(managerPhone, Ct);
            var fleet = Fleet.Create("Test Fleet", FleetType.MotorTeam, managerId, now).Value;
            context.Set<Fleet>().Add(fleet);
            context.Set<Courier>().Add(fleet.AddDriver(userId, "Test Driver", VehicleType.Car, null, now).Value);
            await context.SaveChangesAsync(Ct);
        }

        using var response = otp
            ? await courier.PostAsync("/v1/c/sheba-change/otp", null, Ct)
            : await courier.PostAsJsonAsync("/v1/c/sheba-change", new { sheba = NewAccount, otpCode = ApiStackFixture.Code }, Ct);

        await ProblemAsync(response, HttpStatusCode.Forbidden, "FLEET_DRIVER_NO_SHEBA");
    }

    [Theory]
    [InlineData("/v1/r/me/sheba-change", true)]
    [InlineData("/v1/c/sheba-change", false)]
    public async Task The_current_sheba_cannot_be_requested_again(string path, bool restaurant)
    {
        using var client = await PartnerAsync(restaurant, ApiStackFixture.NewPhone());
        using var sent = await client.PostAsync(path + "/otp", null, Ct);
        sent.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await client.PostAsJsonAsync(path,
            new { sheba = OnboardingTestData.ValidSheba, otpCode = ApiStackFixture.Code }, Ct);

        await ProblemAsync(response, HttpStatusCode.UnprocessableEntity, "SHEBA_UNCHANGED");
    }

    [Theory]
    [InlineData("/v1/r/me/sheba-change/otp", true)]
    [InlineData("/v1/c/sheba-change/otp", false)]
    public async Task Pending_partners_cannot_request_a_step_up_code(string path, bool restaurant)
    {
        using var client = await PartnerAsync(restaurant, ApiStackFixture.NewPhone(), approved: false);

        using var response = await client.PostAsync(path, null, Ct);

        await ProblemAsync(response, HttpStatusCode.Conflict, "NOT_REGISTERED");
    }

    [Fact]
    public async Task An_expired_step_up_code_is_a_validation_error()
    {
        const string path = "/v1/r/me/sheba-change";
        var phone = ApiStackFixture.NewPhone();
        using var client = await PartnerAsync(true, phone);
        using var sent = await client.PostAsync(path + "/otp", null, Ct);
        sent.StatusCode.ShouldBe(HttpStatusCode.OK);

        var expiredAt = TimeProvider.System.GetUtcNow().AddSeconds(-1);
        await using (var context = IdentityDbContext.Create(fx.AppConnection))
        {
            var updated = await context.OtpChallenges
                .Where(challenge => challenge.Phone == phone && challenge.Purpose == OtpPurpose.ShebaChange)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(challenge => challenge.CreatedAt, expiredAt - OtpPolicy.Lifetime)
                    .SetProperty(challenge => challenge.ExpiresAt, expiredAt), Ct);
            updated.ShouldBe(1);
        }

        using var response = await client.PostAsJsonAsync(path, new { sheba = NewAccount, otpCode = ApiStackFixture.Code }, Ct);

        await ProblemAsync(response, HttpStatusCode.UnprocessableEntity, "OTP_EXPIRED");
    }

    [Fact]
    public async Task A_step_up_challenge_with_no_attempts_left_returns_too_many_requests()
    {
        const string path = "/v1/r/me/sheba-change";
        using var client = await PartnerAsync(true, ApiStackFixture.NewPhone());
        using var sent = await client.PostAsync(path + "/otp", null, Ct);
        sent.StatusCode.ShouldBe(HttpStatusCode.OK);

        for (var attempt = 0; attempt < OtpPolicy.MaxAttempts; attempt++)
        {
            using var wrong = await client.PostAsJsonAsync(path, new { sheba = NewAccount, otpCode = "9999" }, Ct);
            wrong.IsSuccessStatusCode.ShouldBeFalse();
        }

        using var response = await client.PostAsJsonAsync(path, new { sheba = NewAccount, otpCode = ApiStackFixture.Code }, Ct);

        await ProblemAsync(response, HttpStatusCode.TooManyRequests, "OTP_TOO_MANY_ATTEMPTS");
    }

    // Keep the fresh sign-in challenge so these flows exercise the purpose-specific cooldown.
    private async Task<HttpClient> PartnerAsync(bool restaurant, string phone, bool approved = true)
    {
        var fixture = new CatalogTestData(fx);
        var now = TimeProvider.System.GetUtcNow();
        await using var context = OnboardingDbContext.Create(fx.AppConnection);
        if (!restaurant)
        {
            var (courier, _) = await _data.CourierSignInAsync(phone, Ct);
            var courierId = await fixture.UserIdOfAsync(phone, Ct);
            var record = Courier.RegisterIndependent(courierId, new IndependentCourierRegistration(
                "Test Courier", NationalId.Create("1234567891").Value, "12\u062834567", VehicleType.Car,
                Sheba.Create(OnboardingTestData.ValidSheba).Value), now).Value;
            if (approved) record.Approve(now).IsSuccess.ShouldBeTrue();
            context.Set<Courier>().Add(record);
            await context.SaveChangesAsync(Ct);
            return courier;
        }

        var city = await fixture.CityAsync(Ct);
        var manager = await fx.SignedInAsync("restaurant", phone);
        var owner = await fixture.UserIdOfAsync(phone, Ct);
        await fixture.RestaurantAsync(city, Ct, manager: owner, active: approved);
        var application = RestaurantApplication.Submit(owner, new RestaurantRegistration(
            "Test Kitchen", "12 Test Street", city.Center.Lat, city.Center.Lng, city.CityId,
            Sheba.Create(OnboardingTestData.ValidSheba).Value, true), now).Value;
        if (approved) application.Approve(now).IsSuccess.ShouldBeTrue();
        context.Set<RestaurantApplication>().Add(application);
        await context.SaveChangesAsync(Ct);
        return manager;
    }

    private static async Task ProtectedResponseAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        response.StatusCode.ShouldBe(expected);
        var raw = await response.Content.ReadAsStringAsync(Ct);
        raw.ShouldNotContain(NewAccount);
        raw.ShouldNotContain(InvalidAccount);
        raw.ShouldNotContain(OnboardingTestData.ValidSheba);
    }

    private static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode expected, string code)
    {
        await ProtectedResponseAsync(response, expected);
        (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe(code);
    }
}
