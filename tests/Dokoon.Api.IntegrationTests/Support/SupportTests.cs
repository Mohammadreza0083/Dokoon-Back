using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Onboarding;
using Dokoon.Modules.Support.Infrastructure;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Support;

public sealed class SupportTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Theory]
    [InlineData("customer", "/v1/support/tickets", "CUSTOMER")]
    [InlineData("restaurant", "/v1/r/support/tickets", "RESTAURANT")]
    [InlineData("courier", "/v1/c/support/tickets", "COURIER")]
    public async Task Only_the_requester_can_read_or_extend_a_ticket(string app, string path, string role)
    {
        var ct = TestContext.Current.CancellationToken;
        using var owner = await SignInAsync(app, ct);
        using var other = await SignInAsync(app, ct);
        using var missingKey = await owner.PostAsJsonAsync(path, new { reasonCode = "other", text = "No key" }, ct);
        missingKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        owner.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        var body = new { reasonCode = "other", text = "Help" };
        using var created = await owner.PostAsJsonAsync(path, body, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var ticket = await created.Content.ReadFromJsonAsync<JsonElement>(ct);
        ticket.GetProperty("requesterRole").GetString().ShouldBe(role);
        ticket.GetProperty("status").GetString().ShouldBe("SUBMITTED");
        ticket.GetProperty("priority").GetString().ShouldBe("NORMAL");
        var id = ticket.GetProperty("id").GetGuid();
        using var replay = await owner.PostAsJsonAsync(path, body, ct);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        var page = await owner.GetFromJsonAsync<JsonElement>(path, ct);
        page.GetProperty("items").GetArrayLength().ShouldBe(1);
        var detail = $"{path}/{id}";
        using var missing = await other.GetAsync(detail, ct);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        other.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var denied = await other.PostAsJsonAsync($"{detail}/messages", new { text = "Other" }, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        owner.DefaultRequestHeaders.Remove("Idempotency-Key");
        owner.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var sent = await owner.PostAsJsonAsync($"{detail}/messages", new { text = "Update" }, ct);
        sent.StatusCode.ShouldBe(HttpStatusCode.Created);
        var result = await owner.GetFromJsonAsync<JsonElement>(detail, ct);
        result.GetProperty("messages").GetArrayLength().ShouldBe(2);
    }

    [Theory]
    [InlineData("customer", "/v1/support/messages")]
    [InlineData("restaurant", "/v1/r/support/messages")]
    public async Task Retired_message_routes_do_not_accept_writes(string app, string path)
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await SignInAsync(app, ct);
        using var response = await client.PostAsJsonAsync(path, new { text = "Use ticket routes" }, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("restaurant", "/v1/r/faq", "/v1/c/faq", HttpStatusCode.Forbidden)]
    [InlineData("courier", "/v1/c/faq", "/v1/r/faq", HttpStatusCode.Unauthorized)] // the courier cookie is not read there
    public async Task A_partner_app_lists_only_its_own_questions(string app, string path, string otherPath, HttpStatusCode refusal)
    {
        var ct = TestContext.Current.CancellationToken;
        using var client = await SignInAsync(app, ct);
        (await client.GetFromJsonAsync<JsonElement>(path, ct)).ValueKind.ShouldBe(JsonValueKind.Array);
        using var denied = await client.GetAsync(otherPath, ct);
        denied.StatusCode.ShouldBe(refusal);
        using var anonymousClient = fx.Api.Client();
        using var anonymous = await anonymousClient.GetAsync(path, ct);
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Courier_consent_needs_csrf_and_replaces_the_callers_saved_choices()
    {
        var ct = TestContext.Current.CancellationToken;
        using var sessionOnly = await fx.CourierSignedInAsync();
        using var denied = await sessionOnly.PutAsJsonAsync("/v1/c/consent", new { performance = true, analytics = false }, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var courier = await SignInAsync("courier", ct);
        using var saved = await courier.PutAsJsonAsync("/v1/c/consent", new { performance = true, analytics = false }, ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var updated = await courier.PutAsJsonAsync("/v1/c/consent", new { performance = false, analytics = true }, ct);
        updated.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await using var db = SupportDbContext.Create(fx.AppConnection);
        var consent = await db.Consents.SingleAsync(ct);
        consent.Performance.ShouldBeFalse();
        consent.Analytics.ShouldBeTrue();
    }

    [Fact]
    public async Task Anonymous_partner_applications_validate_and_rate_limit_per_phone()
    {
        var ct = TestContext.Current.CancellationToken;
        using var anonymous = fx.Api.Client();
        var phone = ApiStackFixture.NewPhone();
        var cityId = Ids.New();
        using var invalid = await anonymous.PostAsJsonAsync("/v1/partner-requests",
            new { kind = "restaurant", name = "Kitchen", phone, cityId }, ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var application = new { kind = "restaurant", name = "Kitchen", phone, cityId, extra = new { business = "Kitchen", address = "Example address" } };
        for (var request = 0; request < 3; request++)
        {
            using var created = await anonymous.PostAsJsonAsync("/v1/partner-requests", application, ct);
            created.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        using var limited = await anonymous.PostAsJsonAsync("/v1/partner-requests", application, ct);
        limited.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        var error = await limited.Content.ReadFromJsonAsync<JsonElement>(ct);
        error.GetProperty("code").GetString().ShouldBe("RATE_LIMITED");
        await using var db = SupportDbContext.Create(fx.AppConnection);
        (await db.Applications.CountAsync(row => row.Phone == phone, ct)).ShouldBe(3);
    }

    private async Task<HttpClient> SignInAsync(string app, CancellationToken ct)
        => app == "courier" ? (await new OnboardingTestData(fx).CourierSignInAsync(ApiStackFixture.NewPhone(), ct)).Client
            : await fx.SignedInAsync(app);
}
