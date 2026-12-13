using System.Net;
using System.Net.Http.Json;
using Dokoon.SharedKernel;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class CheckoutQuoteTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly OrderingTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null, "none")]
    [InlineData("invalid-code", "err")]
    public async Task Quote_recalculates_price_and_sets_minimums_payment_methods_and_promo(string? promo, string status)
    {
        var fixture = await _data.CheckoutAsync(Ct);
        using var response = await fixture.Customer.PostAsJsonAsync(OrderingTestData.QuotePath,
            fixture.Draft(clientPrice: 1, payMethod: "online", promoCode: promo), Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await OrderingTestData.JsonAsync(response, Ct);
        var line = body.GetProperty("lines")[0];
        line.GetProperty("unitPrice").GetInt64().ShouldBe(OrderingTestData.FoodPrice);
        line.GetProperty("total").GetInt64().ShouldBe(200_000);
        line.GetProperty("available").GetBoolean().ShouldBeTrue();
        line.GetProperty("optionIds").GetArrayLength().ShouldBe(0);
        body.GetProperty("itemsTotal").GetInt64().ShouldBe(200_000);
        body.GetProperty("deliveryFee").GetInt64().ShouldBe(20_000);
        body.GetProperty("total").GetInt64().ShouldBe(220_000);
        body.GetProperty("discount").GetInt64().ShouldBe(0);
        body.GetProperty("minOrder").GetInt64().ShouldBe(0);
        body.GetProperty("belowMinBy").GetInt64().ShouldBe(0);
        body.GetProperty("payMethods").EnumerateArray().Select(value => value.GetString()).ShouldContain("cash");
        body.GetProperty("promo").GetProperty("status").GetString().ShouldBe(status);
        if (promo is not null) body.GetProperty("promo").GetProperty("message").GetString().ShouldBe("PROMO_INVALID");
    }

    [Fact]
    public async Task A_closed_restaurant_cannot_quote()
    {
        var fixture = await _data.CheckoutAsync(Ct, open: false);
        using var response = await fixture.Customer.PostAsJsonAsync(OrderingTestData.QuotePath, fixture.Draft(), Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.Conflict, "RESTAURANT_CLOSED", Ct);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_unknown_or_other_customers_address_is_invalid(bool ownedByAnotherCustomer)
    {
        var fixture = await _data.CheckoutAsync(Ct);
        using var other = await fx.SignedInAsync();
        var address = ownedByAnotherCustomer ? await OrderingTestData.AddressAsync(other, fixture.City.Center, Ct) : Ids.New();
        using var response = await fixture.Customer.PostAsJsonAsync(OrderingTestData.QuotePath, fixture.Draft(address), Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.UnprocessableEntity, "ADDRESS_INVALID", Ct);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Delivery_requires_both_the_same_city_and_the_delivery_radius(bool differentCity)
    {
        var fixture = await _data.CheckoutAsync(Ct);
        var address = fixture.AddressId;
        if (differentCity)
        {
            var otherCity = await _data.Catalog.CityAsync(Ct);
            await _data.Catalog.UpdateAsync(fixture.Restaurant.Id, restaurant =>
                restaurant.UpdateProfile(restaurant.Name, restaurant.AddressText, restaurant.Location, otherCity.CityId)
                    .IsSuccess.ShouldBeTrue(), Ct);
        }
        else
        {
            var city = fixture.City;
            await _data.Catalog.UpdateAsync(fixture.Restaurant.Id, restaurant =>
                restaurant.UpdateProfile(restaurant.Name, restaurant.AddressText, city.At(0.005, 0.05), city.CityId)
                    .IsSuccess.ShouldBeTrue(), Ct);
            address = await OrderingTestData.AddressAsync(fixture.Customer, (city.SouthLat + 0.095, city.Center.Lng), Ct);
        }
        using var response = await fixture.Customer.PostAsJsonAsync(OrderingTestData.QuotePath, fixture.Draft(address), Ct);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.UnprocessableEntity, "OUT_OF_ZONE", Ct);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    [InlineData(true, HttpStatusCode.Forbidden)]
    public async Task Quote_needs_a_customer_session(bool signedIn, HttpStatusCode status)
    {
        var fixture = await _data.CheckoutAsync(Ct);
        using var client = signedIn ? fixture.Manager : fx.Api.Client();
        using var response = await client.PostAsJsonAsync(OrderingTestData.QuotePath, fixture.Draft(), Ct);
        response.StatusCode.ShouldBe(status);
    }
}
