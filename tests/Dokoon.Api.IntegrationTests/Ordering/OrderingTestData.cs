using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.SharedKernel;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class OrderingTestData(ApiStackFixture fx)
{
    public const long FoodPrice = 100_000;
    public const string QuotePath = "/v1/checkout/quote";
    public const string OrdersPath = "/v1/orders";
    public const string AddressText = "Central district, Main street 1";
    public const string RecipientPhone = "09121234567";
    public CatalogTestData Catalog { get; } = new(fx);

    public async Task<CheckoutFixture> CheckoutAsync(CancellationToken ct, bool open = true)
    {
        var city = await Catalog.CityAsync(ct);
        var (manager, restaurant) = await Catalog.ManagerAsync(city, ct, r =>
        {
            if (!open) r.SetOpenSwitch(false);
        });
        var category = await Catalog.CategoryAsync(restaurant.Id, "Mains", 1, ct);
        var food = await Catalog.FoodAsync(restaurant.Id, category.Id, "Pizza", FoodPrice, ct);
        var phone = ApiStackFixture.NewPhone();
        var customer = await fx.SignedInAsync(phone: phone);
        var userId = await Catalog.UserIdOfAsync(phone, ct);
        var address = await AddressAsync(customer, city.Center, ct);
        return new CheckoutFixture(customer, manager, city, restaurant, food.Id, address, userId, phone);
    }

    public static object AddressBody((double Lat, double Lng) point, string fullText = AddressText)
        => new { title = "Home", fullText, location = new { lat = point.Lat, lng = point.Lng }, recipientName = "Sara", recipientPhone = RecipientPhone };

    public static async Task<Guid> AddressAsync(HttpClient client, (double Lat, double Lng) point, CancellationToken ct)
    {
        using var response = await client.PostAsJsonAsync("/v1/addresses", AddressBody(point), ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await JsonAsync(response, ct)).GetProperty("id").GetGuid();
    }

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response, CancellationToken ct)
        => await response.Content.ReadFromJsonAsync<JsonElement>(ct);

    public static async Task<JsonElement> ErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code, CancellationToken ct)
    {
        response.StatusCode.ShouldBe(status);
        var body = await JsonAsync(response, ct);
        body.GetProperty("code").GetString().ShouldBe(code);
        return body;
    }

    public static async Task<HttpResponseMessage> PlaceAsync(HttpClient client, object draft, CancellationToken ct, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, OrdersPath) { Content = JsonContent.Create(draft) };
        request.Headers.Add("Idempotency-Key", key ?? Ids.New().ToString());
        return await client.SendAsync(request, ct);
    }
}

public sealed record CheckoutFixture(HttpClient Customer, HttpClient Manager, SeededCity City, Restaurant Restaurant, Guid FoodId, Guid AddressId, Guid CustomerId,
    string Phone = "")
{
    public object Draft(Guid? addressId = null, long? clientPrice = null, string payMethod = "cash", string? promoCode = null,
        string? fulfillmentType = null, string? quoteId = null)
        => new
        {
            restaurantId = Restaurant.Id,
            addressId = addressId ?? AddressId,
            lines = new[] { new { foodId = FoodId, qty = 2, optionIds = Array.Empty<Guid>(), clientUnitPrice = clientPrice } },
            payMethod,
            promoCode,
            fulfillmentType,
            quoteId,
        };
}
