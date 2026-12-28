using System.Net;
using System.Net.Http.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Onboarding;

public sealed class CourierRegistrationTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Registration = "/v1/c/registration";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly OnboardingTestData _data = new(fx);

    [Fact]
    public async Task A_new_courier_can_register_and_upload_one_of_four_required_documents()
    {
        const string nationalId = "1234567891";
        const string plate = "12345678";
        var docs = await _data.CourierDocTypesAsync(Ct);
        var phone = ApiStackFixture.NewPhone();
        var (courier, signedIn) = await _data.CourierSignInAsync(phone, Ct);
        using var client = courier;
        signedIn.GetProperty("status").GetString().ShouldBe("new");
        using var initial = await client.GetAsync("/v1/c/me", Ct);
        var me = await OnboardingTestData.JsonAsync(initial, HttpStatusCode.OK, Ct);
        me.GetProperty("phone").GetString().ShouldBe(phone);
        me.GetProperty("status").GetString().ShouldBe("new");
        me.GetProperty("docs").GetArrayLength().ShouldBe(0);

        using var registered = await client.PostAsJsonAsync(Registration, OnboardingTestData.CourierRegistration(nationalId, plate: plate), Ct);
        registered.StatusCode.ShouldBe(HttpStatusCode.Created);

        using var image = OnboardingTestData.Photo();
        using var uploaded = await client.PostAsync($"/v1/c/documents/{docs[0]}", image, Ct);
        uploaded.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using var profile = await client.GetAsync("/v1/c/me", Ct);
        var body = await OnboardingTestData.JsonAsync(profile, HttpStatusCode.OK, Ct);
        body.GetProperty("status").GetString().ShouldBe("pending");
        var rows = body.GetProperty("docs").EnumerateArray().ToDictionary(d => d.GetProperty("type").GetGuid(), d => d.GetProperty("status").GetString());
        rows.Keys.ShouldBe(docs, ignoreOrder: true);
        rows[docs[0]].ShouldBe("wait");
        foreach (var id in docs.Skip(1)) rows[id].ShouldBe("bad");

        AssertPrivate(signedIn.GetRawText());
        foreach (var response in new[] { initial, registered, uploaded, profile })
            AssertPrivate(await response.Content.ReadAsStringAsync(Ct));
        foreach (var entry in fx.Api.Logs.Events)
            AssertPrivate(entry.RenderMessage() + " " + string.Join(' ', entry.Properties.Values) + " " + entry.Exception);

        static void AssertPrivate(string text)
        {
            text.ShouldNotContain(nationalId);
            text.ShouldNotContain(plate);
        }
    }

    [Fact]
    public async Task A_non_image_document_is_rejected()
    {
        var docs = await _data.CourierDocTypesAsync(Ct);
        var (courier, _) = await _data.CourierSignInAsync(ApiStackFixture.NewPhone(), Ct);
        using var client = courier;
        using var registered = await client.PostAsJsonAsync(Registration, OnboardingTestData.CourierRegistration(), Ct);
        registered.StatusCode.ShouldBe(HttpStatusCode.Created);

        using var file = OnboardingTestData.Photo("not-an-image.jpg");
        using var response = await client.PostAsync($"/v1/c/documents/{docs[0]}", file, Ct);
        (await OnboardingTestData.JsonAsync(response, HttpStatusCode.UnprocessableEntity, Ct)).GetProperty("code").GetString()
            .ShouldBe("UPLOAD_TYPE_NOT_ALLOWED");
    }

    [Fact]
    public async Task An_expired_approved_document_is_ok_and_does_not_block_work()
    {
        var docs = await _data.CourierDocTypesAsync(Ct);
        var phone = ApiStackFixture.NewPhone();
        var (session, _) = await _data.CourierSignInAsync(phone, Ct);
        using var client = session;
        using var registration = await client.PostAsJsonAsync(Registration, OnboardingTestData.CourierRegistration(), Ct);
        registration.StatusCode.ShouldBe(HttpStatusCode.Created);
        var userId = await new CatalogTestData(fx).UserIdOfAsync(phone, Ct);
        var now = TimeProvider.System.GetUtcNow();
        var expiry = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-1);
        using var photo = OnboardingTestData.Photo();
        using var submitted = await client.PostAsync($"/v1/c/documents/{docs[0]}", photo, Ct);
        submitted.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        await using (var context = OnboardingDbContext.Create(fx.AppConnection))
        {
            var courier = await context.Set<Courier>().SingleAsync(row => row.UserId == userId, Ct);
            courier.Approve(now).IsSuccess.ShouldBeTrue();
            var document = await context.Set<PartnerDocument>().SingleAsync(row => row.OwnerUserId == userId && row.DocTypeId == docs[0], Ct);
            document.Approve(expiry);
            await context.SaveChangesAsync(Ct);
        }

        using var response = await client.GetAsync("/v1/c/me", Ct);
        var me = await OnboardingTestData.JsonAsync(response, HttpStatusCode.OK, Ct);
        me.GetProperty("status").GetString().ShouldBe("approved");
        var approved = me.GetProperty("docs").EnumerateArray().Single(row => row.GetProperty("type").GetGuid() == docs[0]);
        approved.GetProperty("status").GetString().ShouldBe("ok");
        approved.GetProperty("expiresAt").GetString().ShouldBe(expiry.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

        await using var scope = fx.Api.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<ICourierDirectory>().CanWorkAsync(userId, Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task A_restaurant_session_cannot_register_a_courier()
    {
        using var client = await fx.SignedInAsync("restaurant");
        using var response = await client.PostAsJsonAsync(Registration, OnboardingTestData.CourierRegistration(), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("1234567892", OnboardingTestData.ValidSheba, "NATIONAL_ID_INVALID")]
    [InlineData("1234567891", "IR890000000000000012344568", "SHEBA_INVALID")]
    public async Task An_invalid_national_id_or_sheba_is_rejected(string nationalId, string sheba, string error)
    {
        var (courier, _) = await _data.CourierSignInAsync(ApiStackFixture.NewPhone(), Ct);
        using var client = courier;
        using var response = await client.PostAsJsonAsync(Registration, OnboardingTestData.CourierRegistration(nationalId, sheba), Ct);

        (await OnboardingTestData.JsonAsync(response, HttpStatusCode.UnprocessableEntity, Ct)).GetProperty("code").GetString().ShouldBe(error);
    }
}
