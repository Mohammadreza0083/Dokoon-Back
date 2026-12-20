using System.Net;
using System.Net.Http.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Api.IntegrationTests.Reviews;

public sealed class SubmitReviewTests(ApiStackFixture fixture) : IClassFixture<ApiStackFixture>
{
    [Theory]
    [InlineData(null)]
    [InlineData(31)]
    public async Task Requires_a_recent_delivery(int? daysAgo)
    {
        var ct = TestContext.Current.CancellationToken;
        var checkout = await new OrderingTestData(fixture).CheckoutAsync(ct);
        var instant = TimeProvider.System.GetUtcNow();
        var clock = new FakeTimeProvider(instant);
        await using var api = fixture.CreatePaymentApi(configureServices: services => services.AddSingleton<TimeProvider>(clock));
        using var client = api.Client();
        client.DefaultRequestHeaders.Authorization = checkout.Customer.DefaultRequestHeaders.Authorization;
        if (daysAgo is { } days)
        {
            await PersistedOrderTestData.SeedAsync(fixture, checkout, OrderStatus.Delivered, instant.AddDays(-days), ct);
        }

        using var response = await SubmitAsync(client, checkout.FoodId, 5, null, ct);
        await OrderingTestData.ErrorAsync(response, HttpStatusCode.Forbidden, "REVIEW_NOT_ALLOWED", ct);
    }

    [Fact]
    public async Task Concurrent_submissions_create_one_review_and_update_catalog_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var checkout = await new OrderingTestData(fixture).CheckoutAsync(ct);
        await DeliverAsync(fixture, checkout, ct);
        var responses = await Task.WhenAll(
            SubmitAsync(checkout.Customer, checkout.FoodId, 5, null, ct),
            SubmitAsync(checkout.Customer, checkout.FoodId, 4, null, ct));
        using var created = responses.Single(r => r.StatusCode == HttpStatusCode.Created);
        (await created.Content.ReadAsStringAsync(ct)).ShouldBeEmpty();
        using var conflict = responses.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        await OrderingTestData.ErrorAsync(conflict, HttpStatusCode.Conflict, "ALREADY_REVIEWED", ct);
        using var retry = await SubmitAsync(checkout.Customer, checkout.FoodId, 5, null, ct);
        await OrderingTestData.ErrorAsync(retry, HttpStatusCode.Conflict, "ALREADY_REVIEWED", ct);
        await FoodRatingProjectionTests.WaitForRatingsAsync(checkout.Customer, checkout, 1, null, ct);
    }

    [Fact]
    public async Task Validates_input_and_requires_customer_authentication()
    {
        var ct = TestContext.Current.CancellationToken;
        var checkout = await new OrderingTestData(fixture).CheckoutAsync(ct);
        using var guest = fixture.Api.Client();
        using var unauthorized = await SubmitAsync(guest, checkout.FoodId, 5, null, ct);
        unauthorized.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var forbidden = await SubmitAsync(checkout.Manager, checkout.FoodId, 5, null, ct);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var stars = await SubmitAsync(checkout.Customer, checkout.FoodId, 6, null, ct);
        await OrderingTestData.ErrorAsync(stars, HttpStatusCode.BadRequest, "VALIDATION_FAILED", ct);
        using var text = await SubmitAsync(checkout.Customer, checkout.FoodId, 5, new string('a', 501), ct);
        await OrderingTestData.ErrorAsync(text, HttpStatusCode.BadRequest, "VALIDATION_FAILED", ct);
    }

    [Fact]
    public async Task Rejects_embedded_nul_in_review_text()
    {
        var ct = TestContext.Current.CancellationToken;
        var checkout = await new OrderingTestData(fixture).CheckoutAsync(ct);
        await DeliverAsync(fixture, checkout, ct);

        using var response = await SubmitAsync(checkout.Customer, checkout.FoodId, 5, "Arrived\0hot", ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.BadRequest, "VALIDATION_FAILED", ct);
    }

    [Fact]
    public async Task Phone_text_is_accepted_but_hidden_from_page_statistics_and_logs()
    {
        var ct = TestContext.Current.CancellationToken;
        var checkout = await new OrderingTestData(fixture).CheckoutAsync(ct);
        await DeliverAsync(fixture, checkout, ct);
        const string text = "Private review marker 0912-345-6789";
        using var response = await SubmitAsync(checkout.Customer, checkout.FoodId, 5, text, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await response.Content.ReadAsStringAsync(ct)).ShouldBeEmpty();

        using var page = await checkout.Customer.GetAsync(Path(checkout.FoodId), ct);
        page.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await CatalogTestData.Json(page, ct);
        json.GetProperty("count").GetInt32().ShouldBe(0);
        json.GetProperty("items").GetArrayLength().ShouldBe(0);
        fixture.Api.Logs.Events.ShouldNotContain(log => log.RenderMessage(null).Contains(text, StringComparison.Ordinal));
    }

    internal static string Path(Guid foodId) => $"/v1/foods/{foodId}/reviews";

    internal static async Task DeliverAsync(ApiStackFixture fixture, CheckoutFixture checkout, CancellationToken ct)
        => await PersistedOrderTestData.SeedAsync(fixture, checkout, OrderStatus.Delivered, TimeProvider.System.GetUtcNow().AddMinutes(-5), ct);

    internal static async Task<HttpResponseMessage> SubmitAsync(HttpClient client, Guid foodId, int stars, string? text, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Path(foodId)) { Content = JsonContent.Create(new { stars, text }) };
        request.Headers.Add("Idempotency-Key", Ids.New().ToString());
        return await client.SendAsync(request, ct);
    }
}
