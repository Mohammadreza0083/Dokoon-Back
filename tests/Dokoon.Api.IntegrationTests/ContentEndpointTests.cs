using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Content.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests;

/// <summary>B-17: public content, app config and the data-driven lists over HTTP.</summary>
public sealed class ContentEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task SeedAsync(params object[] entities)
    {
        await using var context = ContentDbContext.Create(fx.AppConnection);
        context.AddRange(entities);
        await context.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task App_config_is_public_and_has_the_contract_fields()
    {
        var res = await fx.Api.Client().GetAsync("/v1/app/config", Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await res.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("minVersion").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetProperty("maintenance").ValueKind.ShouldBeOneOf(JsonValueKind.True, JsonValueKind.False);
        body.GetProperty("maps").GetArrayLength().ShouldBeGreaterThan(0);
        body.GetProperty("defaultMap").GetString().ShouldNotBeNullOrWhiteSpace();
        body.GetProperty("features").ValueKind.ShouldBe(JsonValueKind.Object);
    }

    [Fact]
    public async Task A_published_page_is_public_and_an_unpublished_one_is_404()
    {
        await using (var clean = ContentDbContext.Create(fx.AppConnection))
        {
            await clean.Pages.Where(p => p.Key == ContentKey.Terms || p.Key == ContentKey.Privacy).ExecuteDeleteAsync(Ct);
        }

        var terms = ContentPage.Draft(ContentKey.Terms, "Terms", "Terms body", "4");
        terms.Publish(DateTimeOffset.UtcNow);
        await SeedAsync(terms, ContentPage.Draft(ContentKey.Privacy, "Privacy", "draft", "1"));
        var c = fx.Api.Client();

        var page = await c.GetFromJsonAsync<JsonElement>("/v1/content/terms", Ct);
        page.GetProperty("title").GetString().ShouldBe("Terms");
        page.GetProperty("body").GetString().ShouldBe("Terms body");
        page.GetProperty("version").GetString().ShouldBe("4");

        var draft = await c.GetAsync("/v1/content/privacy", Ct);
        draft.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await draft.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("NOT_FOUND");
    }

    [Fact]
    public async Task The_cookies_page_is_404_until_it_is_published()
    {
        await using (var clean = ContentDbContext.Create(fx.AppConnection))
        {
            await clean.Pages.Where(p => p.Key == ContentKey.Cookies).ExecuteDeleteAsync(Ct);
        }

        var client = fx.Api.Client();
        (await client.GetAsync("/v1/content/cookies", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var page = ContentPage.Draft(ContentKey.Cookies, "Cookies", "Cookies body", "1");
        page.Publish(DateTimeOffset.UtcNow);
        await SeedAsync(page);

        (await client.GetFromJsonAsync<JsonElement>("/v1/content/cookies", Ct)).GetProperty("body").GetString().ShouldBe("Cookies body");
    }

    [Theory]
    [InlineData("/v1/content/faq")]
    [InlineData("/v1/content/TERMS")]
    public async Task An_unknown_page_key_is_422(string path)
        => (await fx.Api.Client().GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

    [Fact]
    public async Task Support_info_is_public()
    {
        var body = await fx.Api.Client().GetFromJsonAsync<JsonElement>("/v1/support/info", Ct);

        body.GetProperty("contacts").ValueKind.ShouldBe(JsonValueKind.Array);
        body.GetProperty("faqs").ValueKind.ShouldBe(JsonValueKind.Array);
        body.GetProperty("socials").ValueKind.ShouldBe(JsonValueKind.Array);
        body.GetProperty("activeOrderGraceMinutes").GetInt32().ShouldBeGreaterThanOrEqualTo(0);
        body.GetProperty("attachments").GetProperty("maxCount").ValueKind.ShouldBe(JsonValueKind.Number);
        body.TryGetProperty("restaurantPriorityPhone", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Restaurant_lists_need_a_restaurant_session()
    {
        var label = "doc-" + Guid.NewGuid().ToString("N")[..6];
        await SeedAsync(
            DocType.Create(PartnerAudience.Restaurant, label, "hint", true, ["image/jpeg"], 5, -10_000));

        (await fx.Api.Client().GetAsync("/v1/r/doc-types", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var customer = await fx.SignedInAsync("customer");
        (await customer.GetAsync("/v1/r/doc-types", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await customer.GetAsync("/v1/r/reject-reasons", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var restaurant = await fx.SignedInAsync("restaurant");
        var docs = await restaurant.GetFromJsonAsync<JsonElement>("/v1/r/doc-types", Ct);
        var mine = docs.EnumerateArray().Single(d => d.GetProperty("label").GetString() == label);
        mine.GetProperty("hint").GetString().ShouldBe("hint");
        mine.GetProperty("accept")[0].GetString().ShouldBe("image/jpeg");
        mine.GetProperty("maxMb").GetInt32().ShouldBe(5);

        var reasons = await restaurant.GetFromJsonAsync<JsonElement>("/v1/r/reject-reasons", Ct);
        reasons.GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Courier_doc_types_need_a_courier_session_and_use_the_courier_shape()
    {
        var label = "cdoc-" + Guid.NewGuid().ToString("N")[..6];
        await SeedAsync(DocType.Create(PartnerAudience.Courier, label, "front side", true, ["image/png"], 5, -10_000));

        var restaurant = await fx.SignedInAsync("restaurant");
        (await restaurant.GetAsync("/v1/c/doc-types", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var courier = await fx.CourierSignedInAsync();
        var docs = await courier.GetFromJsonAsync<JsonElement>("/v1/c/doc-types", Ct);
        var mine = docs.EnumerateArray().Single(d => d.GetProperty("label").GetString() == label);
        mine.GetProperty("sub").GetString().ShouldBe("front side");
        mine.GetProperty("required").GetBoolean().ShouldBeTrue();
    }
}
