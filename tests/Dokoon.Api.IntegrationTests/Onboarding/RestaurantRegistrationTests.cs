using System.Net;
using System.Net.Http.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.Modules.Catalog.Infrastructure.Persistence;
using Dokoon.Modules.Content.Domain;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Onboarding;

public sealed class RestaurantRegistrationTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Route = "/v1/r/registration";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly CatalogTestData _catalog = new(fx);
    private readonly OnboardingTestData _data = new(fx);

    [Theory]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    [InlineData(true, HttpStatusCode.Forbidden)]
    public async Task Registration_requires_a_restaurant_session(bool customer, HttpStatusCode status)
    {
        using var client = customer ? await fx.SignedInAsync() : fx.Api.Client();
        using var response = await client.PostAsJsonAsync(Route, OnboardingTestData.Registration(35.7, 51.4), Ct);
        response.StatusCode.ShouldBe(status);
    }

    [Fact]
    public async Task A_new_manager_can_submit_and_finish_required_documents()
    {
        var phone = ApiStackFixture.NewPhone();
        var (restaurant, signedIn) = await _data.RestaurantSignInAsync(phone, Ct);
        using var client = restaurant;
        signedIn.GetProperty("status").GetString().ShouldBe("new");
        using (var initial = await client.GetAsync(Route + "/status", Ct))
        {
            var body = await OnboardingTestData.JsonAsync(initial, HttpStatusCode.OK, Ct);
            body.GetProperty("status").GetString().ShouldBe("new");
            body.GetProperty("missingDocTypeIds").GetArrayLength().ShouldBe(0);
        }

        var city = await _catalog.CityAsync(Ct);
        using var stale = await client.PostAsJsonAsync(Route,
            OnboardingTestData.Registration(city.Center.Lat, city.Center.Lng, acceptedTermsVersion: "stale"), Ct);
        (await OnboardingTestData.JsonAsync(stale, HttpStatusCode.UnprocessableEntity, Ct)).GetProperty("code").GetString()
            .ShouldBe("TERMS_NOT_ACCEPTED");

        var doc = await _data.DocTypeAsync(PartnerAudience.Restaurant, "business-license", true, DocTypeStage.Registration, Ct);
        var later = await _data.DocTypeAsync(PartnerAudience.Restaurant, "health-permit", true, DocTypeStage.Later, Ct);
        using var submit = await client.PostAsJsonAsync(Route, OnboardingTestData.Registration(city.Center.Lat, city.Center.Lng), Ct);
        (await OnboardingTestData.JsonAsync(submit, HttpStatusCode.Created, Ct)).GetProperty("status").GetString().ShouldBe("pending");

        using var missing = await client.GetAsync(Route + "/status", Ct);
        var incomplete = await OnboardingTestData.JsonAsync(missing, HttpStatusCode.OK, Ct);
        incomplete.GetProperty("status").GetString().ShouldBe("needs_docs");
        var missingIds = incomplete.GetProperty("missingDocTypeIds").EnumerateArray().Select(item => item.GetGuid()).ToArray();
        missingIds.ShouldContain(doc);
        missingIds.ShouldNotContain(later);

        var upload = await OnboardingTestData.UploadAsync(client, Ct);
        using var attached = await client.PostAsJsonAsync("/v1/r/docs", new { docTypeId = doc, uploadId = upload }, Ct);
        attached.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var complete = await client.GetAsync(Route + "/status", Ct);
        (await OnboardingTestData.JsonAsync(complete, HttpStatusCode.OK, Ct)).GetProperty("status").GetString().ShouldBe("pending");

        await _data.ResetOtpResendWindowAsync(phone, Ct);
        var (secondSession, secondSignIn) = await _data.RestaurantSignInAsync(phone, Ct);
        using (secondSession)
        {
            secondSignIn.GetProperty("status").GetString().ShouldBe("pending");
        }
    }

    [Fact]
    public async Task An_out_of_zone_address_is_rejected()
    {
        using var client = await fx.SignedInAsync("restaurant");
        using var response = await client.PostAsJsonAsync(Route, OnboardingTestData.Registration(89, 179), Ct);

        (await OnboardingTestData.JsonAsync(response, HttpStatusCode.UnprocessableEntity, Ct)).GetProperty("code").GetString().ShouldBe("OUT_OF_ZONE");
    }

    [Fact]
    public async Task Invalid_sheba_has_a_field_error()
    {
        var city = await _catalog.CityAsync(Ct);
        using var client = await fx.SignedInAsync("restaurant");
        using var response = await client.PostAsJsonAsync(Route, OnboardingTestData.Registration(city.Center.Lat, city.Center.Lng, "IR000"), Ct);

        var error = await OnboardingTestData.JsonAsync(response, HttpStatusCode.UnprocessableEntity, Ct);
        error.GetProperty("code").GetString().ShouldBe("SHEBA_INVALID");
        error.GetProperty("details").GetProperty("fields").TryGetProperty("sheba", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task An_upload_belonging_to_another_user_cannot_be_attached()
    {
        var city = await _catalog.CityAsync(Ct);
        var docTypeId = await _data.DocTypeAsync(PartnerAudience.Restaurant, "foreign-upload", false, DocTypeStage.Registration, Ct);
        using var owner = await fx.SignedInAsync("restaurant");
        using var other = await fx.SignedInAsync("restaurant");
        var uploadId = await OnboardingTestData.UploadAsync(owner, Ct);

        using var response = await other.PostAsJsonAsync(Route,
            OnboardingTestData.Registration(city.Center.Lat, city.Center.Lng, docs: [new { docTypeId, uploadId }]), Ct);

        (await OnboardingTestData.JsonAsync(response, HttpStatusCode.UnprocessableEntity, Ct)).GetProperty("code").GetString().ShouldBe("UPLOAD_NOT_FOUND");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_unknown_document_type_is_rejected(bool attach)
    {
        var city = await _catalog.CityAsync(Ct);
        using var client = await fx.SignedInAsync("restaurant");
        if (attach) await SubmitAsync(client, city);
        var document = new { docTypeId = Ids.New(), uploadId = await OnboardingTestData.UploadAsync(client, Ct) };

        using var response = attach
            ? await client.PostAsJsonAsync("/v1/r/docs", document, Ct)
            : await client.PostAsJsonAsync(Route, OnboardingTestData.Registration(city.Center.Lat, city.Center.Lng, docs: [document]), Ct);

        (await OnboardingTestData.JsonAsync(response, HttpStatusCode.UnprocessableEntity, Ct)).GetProperty("code").GetString()
            .ShouldBe("DOC_TYPE_UNKNOWN");
    }

    [Fact]
    public async Task Attaching_a_document_requires_an_existing_application()
    {
        using var client = await fx.SignedInAsync("restaurant");
        var docTypeId = await _data.DocTypeAsync(PartnerAudience.Restaurant, "no-application", false, DocTypeStage.Registration, Ct);
        var uploadId = await OnboardingTestData.UploadAsync(client, Ct);

        using var response = await client.PostAsJsonAsync("/v1/r/docs", new { docTypeId, uploadId }, Ct);

        (await OnboardingTestData.JsonAsync(response, HttpStatusCode.Conflict, Ct)).GetProperty("code").GetString().ShouldBe("NOT_REGISTERED");
    }

    [Fact]
    public async Task An_existing_application_cannot_attach_another_users_upload()
    {
        using var client = await fx.SignedInAsync("restaurant");
        using var other = await fx.SignedInAsync("restaurant");
        await SubmitAsync(client, await _catalog.CityAsync(Ct));
        var docTypeId = await _data.DocTypeAsync(PartnerAudience.Restaurant, "foreign-attach", false, DocTypeStage.Registration, Ct);
        var uploadId = await OnboardingTestData.UploadAsync(other, Ct);

        using var response = await client.PostAsJsonAsync("/v1/r/docs", new { docTypeId, uploadId }, Ct);

        (await OnboardingTestData.JsonAsync(response, HttpStatusCode.UnprocessableEntity, Ct)).GetProperty("code").GetString()
            .ShouldBe("UPLOAD_NOT_FOUND");
    }

    [Fact]
    public async Task Registration_rejects_more_than_ten_documents()
    {
        var city = await _catalog.CityAsync(Ct);
        using var client = await fx.SignedInAsync("restaurant");
        var docs = new object[11];
        for (var i = 0; i < docs.Length; i++)
        {
            var key = FormattableString.Invariant($"document-limit-{i}");
            var docTypeId = await _data.DocTypeAsync(PartnerAudience.Restaurant, key, false, DocTypeStage.Registration, Ct);
            var uploadId = await OnboardingTestData.UploadAsync(client, Ct);
            docs[i] = new { docTypeId, uploadId };
        }

        using var response = await client.PostAsJsonAsync(Route, OnboardingTestData.Registration(city.Center.Lat, city.Center.Lng, docs: docs), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    private async Task SubmitAsync(HttpClient client, SeededCity city)
    {
        await _data.PublishFixtureTermsAsync(Ct);
        using var response = await client.PostAsJsonAsync(Route, OnboardingTestData.Registration(city.Center.Lat, city.Center.Lng), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_pending_restaurant_has_masked_payout_details_and_is_hidden_from_customers()
    {
        var city = await _catalog.CityAsync(Ct);
        using var restaurant = await fx.SignedInAsync("restaurant");
        await _data.PublishFixtureTermsAsync(Ct);
        using var submit = await restaurant.PostAsJsonAsync(Route, OnboardingTestData.Registration(city.Center.Lat, city.Center.Lng), Ct);
        await OnboardingTestData.JsonAsync(submit, HttpStatusCode.Created, Ct);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var interval = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        try
        {
            while (await interval.WaitForNextTickAsync(timeout.Token))
            {
                using var me = await restaurant.GetAsync("/v1/r/me", timeout.Token);
                if (me.StatusCode == HttpStatusCode.Forbidden) continue;
                var body = await OnboardingTestData.JsonAsync(me, HttpStatusCode.OK, Ct);
                var id = body.GetProperty("id").GetGuid();
                await using var catalog = CatalogDbContext.Create(fx.AppConnection);
                (await catalog.Restaurants.SingleAsync(row => row.Id == id, Ct)).Status.ShouldBe(RestaurantStatus.Pending);
                body.GetProperty("shebaMasked").GetString().ShouldBe(OnboardingTestData.MaskedSheba);
                body.GetProperty("termsAccepted").GetBoolean().ShouldBeTrue();
                body.GetProperty("termsVersion").GetString().ShouldBe(OnboardingTestData.PartnerTermsVersion);
                using var customer = await fx.SignedInAsync();
                using var response = await customer.GetAsync($"/v1/restaurants/{id}", Ct);
                response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
                return;
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !Ct.IsCancellationRequested)
        {
            // Report the polling deadline as an assertion below.
        }
        Assert.Fail("Pending restaurant profile did not become available within 15 s.");
    }
}
